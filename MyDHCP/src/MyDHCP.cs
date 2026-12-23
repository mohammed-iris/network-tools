// MyDHCP - a small DHCP server with a GUI and editable options.
// Build: csc /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll MyDHCP.cs
// Written for the C# 5 compiler that ships with Windows (no newer syntax).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class IpUtil
{
    public static uint ToU(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }
    public static IPAddress FromU(uint u)
    {
        return new IPAddress(new byte[] { (byte)(u >> 24), (byte)(u >> 16), (byte)(u >> 8), (byte)u });
    }
    public static IPAddress ParseV4(string s)
    {
        IPAddress a;
        s = (s ?? "").Trim();
        if (s.Length == 0) return null;
        if (!IPAddress.TryParse(s, out a) || a.AddressFamily != AddressFamily.InterNetwork || s.Count(c => c == '.') != 3) return null;
        return a;
    }
    public static bool IsValidMask(IPAddress m)
    {
        uint u = ToU(m);
        uint inv = ~u;
        return u != 0 && (inv & (inv + 1)) == 0;
    }
    // Accepts AA:BB:CC:DD:EE:FF, AA-BB-..., AABB.CCDD.EEFF or AABBCCDDEEFF.
    public static string NormalizeMac(string s)
    {
        var hex = new string((s ?? "").Where(Uri.IsHexDigit).ToArray()).ToUpperInvariant();
        if (hex.Length != 12) return null;
        var parts = new List<string>();
        for (int i = 0; i < 12; i += 2) parts.Add(hex.Substring(i, 2));
        return string.Join("-", parts);
    }
}

class Lease
{
    public string Mac;
    public IPAddress Ip;
    public string Host = "";
    public DateTime Expires;
    public bool OfferOnly;   // offered but not yet accepted by the client
    public bool Declined;    // client reported the address is already in use
}

class ServerSettings
{
    public IPAddress ServerIp, Mask, Gateway, Dns1, Dns2;
    public int InterfaceIndex = -1;   // Windows IPv4 interface index of the chosen card
    public string InterfaceName = "";
    public uint PoolStart, PoolEnd;
    public int LeaseSeconds;
    public string Domain = "";
    public Dictionary<string, IPAddress> Reserved = new Dictionary<string, IPAddress>();
    public Dictionary<string, string> ReservedNames = new Dictionary<string, string>();
    public string LeaseFile = "";     // where leases are saved so they survive a restart ("" = don't save)
    public bool PingCheck = true;     // ping an address before offering it, skip it if something answers
}

// Sends one DHCP Discover out of a single card and reports every server that answers with an Offer.
// Used before starting, to find another DHCP server (e.g. a router) already on that network.
static class DhcpProbe
{
    public class Result
    {
        public bool Ran;            // false = the check itself could not run (Error says why)
        public string Error = "";
        public List<string> Servers = new List<string>();   // "192.168.10.1 (offered 192.168.10.57)"
    }

    public static Result Run(IPAddress localIp, int ifIndex, byte[] mac, int listenMs)
    {
        var res = new Result();
        Socket sock = null;
        try
        {
            sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            sock.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            sock.EnableBroadcast = true;
            sock.Bind(new IPEndPoint(localIp, 68));
            sock.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.PacketInformation, true);
            if (ifIndex > 0)
                try { sock.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31 /* IP_UNICAST_IF */, IPAddress.HostToNetworkOrder(ifIndex)); } catch { }

            var rnd = new Random();
            var xid = new byte[4]; rnd.NextBytes(xid);
            var p = new byte[300];
            p[0] = 1; p[1] = 1; p[2] = 6;
            Array.Copy(xid, 0, p, 4, 4);
            p[10] = 0x80;                                  // ask servers to broadcast the reply
            Array.Copy(mac, 0, p, 28, Math.Min(6, mac.Length));
            p[236] = 99; p[237] = 130; p[238] = 83; p[239] = 99;
            int i = 240;
            p[i++] = 53; p[i++] = 1; p[i++] = 1;           // DHCPDISCOVER
            p[i++] = 55; p[i++] = 3; p[i++] = 1; p[i++] = 3; p[i++] = 54;
            p[i++] = 255;
            sock.SendTo(p, new IPEndPoint(IPAddress.Broadcast, 67));
            res.Ran = true;

            var until = DateTime.Now.AddMilliseconds(listenMs);
            var buf = new byte[1500];
            while (DateTime.Now < until)
            {
                int left = (int)(until - DateTime.Now).TotalMilliseconds;
                if (left <= 0 || !sock.Poll(left * 1000, SelectMode.SelectRead)) break;
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                SocketFlags flags = SocketFlags.None;
                IPPacketInformation info;
                int n;
                try { n = sock.ReceiveMessageFrom(buf, 0, buf.Length, ref flags, ref from, out info); }
                catch (SocketException) { continue; }
                if (ifIndex > 0 && info.Interface != ifIndex) continue;
                if (n < 240 || buf[0] != 2) continue;
                if (buf[4] != xid[0] || buf[5] != xid[1] || buf[6] != xid[2] || buf[7] != xid[3]) continue;
                IPAddress serverId = ((IPEndPoint)from).Address;
                bool isOffer = false;
                int j = 240;
                while (j + 1 < n && buf[j] != 255)
                {
                    if (buf[j] == 0) { j++; continue; }
                    int len = buf[j + 1];
                    if (j + 2 + len > n) break;
                    if (buf[j] == 53 && len == 1 && buf[j + 2] == 2) isOffer = true;
                    if (buf[j] == 54 && len == 4) serverId = new IPAddress(new[] { buf[j + 2], buf[j + 3], buf[j + 4], buf[j + 5] });
                    j += 2 + len;
                }
                if (!isOffer) continue;
                var offered = new IPAddress(new[] { buf[16], buf[17], buf[18], buf[19] });
                string entry = serverId + " (offered " + offered + ")";
                if (!res.Servers.Any(s => s.StartsWith(serverId + " "))) res.Servers.Add(entry);
            }
        }
        catch (Exception ex) { res.Ran = false; res.Error = ex.Message; }
        finally { if (sock != null) sock.Close(); }
        return res;
    }
}

class DhcpServer
{
    const byte DISCOVER = 1, OFFER = 2, REQUEST = 3, DECLINE = 4, ACK = 5, NAK = 6, RELEASE = 7, INFORM = 8;

    public event Action<string> Log;
    // DORA stage events: mac, transaction id, host name, stage ("DISCOVER", "OFFER", "REQUEST", "ACK", "NAK", ...), ip
    public event Action<string, uint, string, string, IPAddress> Stage;
    public readonly object Lock = new object();
    public ServerSettings Settings { get { return s; } }
    readonly Dictionary<string, Lease> leases = new Dictionary<string, Lease>(); // key: MAC, or "declined:IP"
    ServerSettings s;
    UdpClient udp;
    Thread thread;
    volatile bool running;

    public bool Running { get { return running; } }

    void L(string msg) { var h = Log; if (h != null) h(DateTime.Now.ToString("HH:mm:ss") + "  " + msg); }
    void St(string mac, uint xid, string host, string stage, IPAddress ip) { var h = Stage; if (h != null) h(mac, xid, host, stage, ip); }

    public void Start(ServerSettings settings)
    {
        s = settings;
        udp = new UdpClient(AddressFamily.InterNetwork);
        udp.EnableBroadcast = true;
        // 1) Bind to the chosen card's own address.
        try { udp.Client.Bind(new IPEndPoint(s.ServerIp, 67)); }
        catch { udp.Close(); throw; }
        // 2) Ask Windows to report which card each packet arrived on, so packets from other cards can be dropped.
        udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.PacketInformation, true);
        // 3) Force everything we send (including 255.255.255.255 broadcasts) out of the chosen card only.
        if (s.InterfaceIndex > 0)
        {
            try { udp.Client.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31 /* IP_UNICAST_IF */, IPAddress.HostToNetworkOrder(s.InterfaceIndex)); }
            catch (Exception ex) { L("Note: could not pin outgoing packets to the card (" + ex.Message + ")"); }
        }
        running = true;
        L("Server started on " + s.InterfaceName + " (" + s.ServerIp + ", interface #" + s.InterfaceIndex + ") only.  Pool " + IpUtil.FromU(s.PoolStart) + " - " + IpUtil.FromU(s.PoolEnd));
        LoadLeases();
        thread = new Thread(Loop) { IsBackground = true, Name = "DHCP" };
        thread.Start();
    }

    public void Stop()
    {
        if (!running) return;
        running = false;
        try { udp.Close(); } catch { }
        lock (Lock) SaveLeases();
        L("Server stopped.");
    }

    // ---------- lease file: one line per lease  MAC|IP|host|expiry (UTC ticks)

    void LoadLeases()
    {
        lock (Lock)
        {
            leases.Clear();
            if (s.LeaseFile.Length == 0 || !File.Exists(s.LeaseFile)) return;
            int kept = 0, dropped = 0;
            try
            {
                foreach (var line in File.ReadAllLines(s.LeaseFile))
                {
                    var p = line.Split('|');
                    if (p.Length < 4) continue;
                    var ip = IpUtil.ParseV4(p[1]);
                    long ticks;
                    if (ip == null || !long.TryParse(p[3], out ticks) || ticks < 0 || ticks > DateTime.MaxValue.Ticks) continue;
                    var exp = new DateTime(ticks, DateTimeKind.Utc).ToLocalTime();
                    IPAddress res;
                    bool reservedHere = s.Reserved.TryGetValue(p[0], out res) && res.Equals(ip);
                    bool fits = InSubnet(ip) && (reservedHere || (InPool(ip) && IsFree(ip, p[0])));
                    if (exp <= DateTime.Now || !fits) { dropped++; continue; }
                    leases[p[0]] = new Lease { Mac = p[0], Ip = ip, Host = p[2], Expires = exp };
                    kept++;
                }
            }
            catch (Exception ex) { L("Could not read saved leases: " + ex.Message); return; }
            if (kept + dropped > 0) L("Restored " + kept + " saved lease(s)" + (dropped > 0 ? ", dropped " + dropped + " expired or outside this pool" : ""));
        }
    }

    // Call with Lock held.
    void SaveLeases()
    {
        if (s == null || s.LeaseFile.Length == 0) return;
        try
        {
            var sb = new StringBuilder();
            foreach (var l in leases.Values.Where(x => !x.OfferOnly && !x.Declined))
                sb.AppendLine(l.Mac + "|" + l.Ip + "|" + (l.Host ?? "").Replace("|", " ") + "|" + l.Expires.ToUniversalTime().Ticks);
            string tmp = s.LeaseFile + ".tmp";
            File.WriteAllText(tmp, sb.ToString());
            File.Copy(tmp, s.LeaseFile, true);
            File.Delete(tmp);
        }
        catch (Exception ex) { L("Could not save leases: " + ex.Message); }
    }

    static bool AnswersPing(IPAddress ip)
    {
        try { using (var p = new Ping()) return p.Send(ip, 400).Status == IPStatus.Success; }
        catch { return false; }
    }

    public List<Lease> Snapshot()
    {
        lock (Lock)
        {
            CleanExpired();
            return leases.Values.Select(l => new Lease { Mac = l.Mac, Ip = l.Ip, Host = l.Host, Expires = l.Expires, OfferOnly = l.OfferOnly, Declined = l.Declined })
                                .OrderBy(l => IpUtil.ToU(l.Ip)).ToList();
        }
    }

    public void ClearLeases() { lock (Lock) { leases.Clear(); SaveLeases(); } L("All leases cleared."); }

    void Loop()
    {
        while (running)
        {
            try
            {
                var buf = new byte[1500];
                EndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                SocketFlags flags = SocketFlags.None;
                IPPacketInformation info;
                int n = udp.Client.ReceiveMessageFrom(buf, 0, buf.Length, ref flags, ref ep, out info);
                if (s.InterfaceIndex > 0 && info.Interface != s.InterfaceIndex) continue;   // arrived on another card: ignore
                var data = new byte[n];
                Array.Copy(buf, data, n);
                Handle(data);
            }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { if (!running) break; Thread.Sleep(20); }   // e.g. ICMP "port unreachable" noise
            catch (Exception ex) { L("Error: " + ex.Message); }
        }
    }

    // ---------- protocol ----------

    // Host names come from the network and go into the lease file, the log and the window: printable text only.
    static string CleanHost(byte[] raw)
    {
        var sb = new StringBuilder();
        foreach (byte b in raw) if (b >= 32 && b < 127 && b != '|' && sb.Length < 63) sb.Append((char)b);
        return sb.ToString().Trim();
    }

    void Handle(byte[] d)
    {
        if (d.Length < 240 || d[0] != 1) return;                                   // BOOTREQUEST only
        if (d[236] != 99 || d[237] != 130 || d[238] != 83 || d[239] != 99) return; // magic cookie
        int hlen = Math.Min((int)d[2], 16);
        if (hlen < 6) return;
        string mac = BitConverter.ToString(d, 28, 6);

        var opts = new Dictionary<byte, byte[]>();
        int i = 240;
        while (i < d.Length)
        {
            byte code = d[i];
            if (code == 0) { i++; continue; }
            if (code == 255 || i + 1 >= d.Length) break;
            int len = d[i + 1];
            if (i + 2 + len > d.Length) break;
            var v = new byte[len];
            Array.Copy(d, i + 2, v, 0, len);
            opts[code] = v;
            i += 2 + len;
        }
        if (!opts.ContainsKey(53) || opts[53].Length != 1) return;
        byte type = opts[53][0];

        string host = opts.ContainsKey(12) ? CleanHost(opts[12]) : "";
        IPAddress requested = (opts.ContainsKey(50) && opts[50].Length == 4) ? new IPAddress(opts[50]) : null;
        IPAddress serverId = (opts.ContainsKey(54) && opts[54].Length == 4) ? new IPAddress(opts[54]) : null;
        var ciaddrBytes = new byte[4]; Array.Copy(d, 12, ciaddrBytes, 0, 4);
        IPAddress ciaddr = IpUtil.ToU(new IPAddress(ciaddrBytes)) != 0 ? new IPAddress(ciaddrBytes) : null;
        uint xid = ((uint)d[4] << 24) | ((uint)d[5] << 16) | ((uint)d[6] << 8) | d[7];

        if (type == DISCOVER) { HandleDiscover(d, mac, xid, host, requested); return; }

        lock (Lock)
        {
            CleanExpired();
            switch (type)
            {
                case REQUEST:
                {
                    if (serverId != null && !serverId.Equals(s.ServerIp))
                    {
                        Lease mine;
                        if (leases.TryGetValue(mac, out mine) && mine.OfferOnly) leases.Remove(mac);
                        L("REQUEST from " + mac + " is for another server (" + serverId + ") - ignored");
                        St(mac, xid, host, "OTHERSERVER", serverId);
                        return;
                    }
                    var want = requested ?? ciaddr;
                    if (want == null) return;
                    St(mac, xid, host, serverId != null ? "REQUEST" : "RENEW", want);
                    if (IsAllowed(mac, want))
                    {
                        Lease old;
                        string keepHost = host;
                        if (keepHost.Length == 0 && leases.TryGetValue(mac, out old)) keepHost = old.Host;
                        leases[mac] = new Lease { Mac = mac, Ip = want, Host = keepHost, Expires = DateTime.Now.AddSeconds(s.LeaseSeconds) };
                        Send(Build(d, ACK, want, true), d);
                        SaveLeases();
                        St(mac, xid, keepHost, "ACK", want);
                        L("REQUEST from " + mac + Named(keepHost) + " for " + want + " -> ACK");
                    }
                    else if (serverId == null && !leases.ContainsKey(mac) && InSubnet(want))
                    {
                        // Not our device: another DHCP server on this network may have given it this address.
                        // Refusing it would throw that device off the network, so stay silent (RFC 2131, 4.3.2).
                        L("REQUEST from " + mac + " for " + want + " - not leased by this server, ignored");
                        St(mac, xid, host, "NOTOURS", want);
                    }
                    else
                    {
                        Send(Build(d, NAK, null, false), d, true);
                        St(mac, xid, host, "NAK", want);
                        L("REQUEST from " + mac + " for " + want + " -> NAK (not available)");
                    }
                    break;
                }
                case DECLINE:
                {
                    Lease own;
                    if (requested == null || !leases.TryGetValue(mac, out own) || !own.Ip.Equals(requested))
                    {
                        L("DECLINE from " + mac + " for an address it was not given - ignored");
                        return;
                    }
                    leases.Remove(mac);
                    St(mac, xid, host, "DECLINE", requested);
                    leases["declined:" + requested] = new Lease { Mac = "(in use by another device)", Ip = requested, Expires = DateTime.Now.AddMinutes(10), Declined = true };
                    SaveLeases();
                    L("DECLINE from " + mac + ": " + requested + " is already in use - blocked for 10 minutes");
                    break;
                }
                case RELEASE:
                {
                    Lease cur;
                    if (leases.TryGetValue(mac, out cur) && (ciaddr == null || cur.Ip.Equals(ciaddr)))
                    {
                        leases.Remove(mac);
                        SaveLeases();
                        St(mac, xid, cur.Host, "RELEASE", cur.Ip);
                        L("RELEASE from " + mac + ": " + cur.Ip + " is free again");
                    }
                    break;
                }
                case INFORM:
                {
                    Send(Build(d, ACK, null, false), d);
                    St(mac, xid, host, "INFORM", ciaddr);
                    L("INFORM from " + mac + (ciaddr != null ? " (" + ciaddr + ")" : "") + " -> ACK with options");
                    break;
                }
            }
        }
    }

    // DISCOVER is handled outside the main lock so the ping check never freezes the window.
    void HandleDiscover(byte[] d, string mac, uint xid, string host, IPAddress requested)
    {
        St(mac, xid, host, "DISCOVER", requested);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            IPAddress ip;
            bool skipPing;
            lock (Lock)
            {
                CleanExpired();
                ip = Allocate(mac, requested);
                if (ip == null) { L("DISCOVER from " + mac + " - pool is full, no offer sent"); St(mac, xid, host, "POOLFULL", null); return; }
                Lease cur; IPAddress res;
                // No ping needed if this device already holds / was just offered this IP, or it is reserved for it.
                skipPing = !s.PingCheck || (leases.TryGetValue(mac, out cur) && cur.Ip.Equals(ip)) || (s.Reserved.TryGetValue(mac, out res) && res.Equals(ip));
                // Hold the address while we check it, so nothing else takes it. A lease that is still running stays as it is.
                if (!(leases.TryGetValue(mac, out cur) && !cur.OfferOnly && cur.Ip.Equals(ip)))
                    leases[mac] = new Lease { Mac = mac, Ip = ip, Host = host, Expires = DateTime.Now.AddSeconds(60), OfferOnly = true };
            }
            if (!skipPing && AnswersPing(ip))
            {
                lock (Lock)
                {
                    leases.Remove(mac);
                    leases["declined:" + ip] = new Lease { Mac = "(answered ping)", Ip = ip, Expires = DateTime.Now.AddMinutes(10), Declined = true };
                }
                L(ip + " answered a ping, so another device already uses it. Skipped it (blocked for 10 minutes).");
                St(mac, xid, host, "INUSE", ip);
                requested = null;
                continue;
            }
            Send(Build(d, OFFER, ip, true), d);
            St(mac, xid, host, "OFFER", ip);
            L("DISCOVER from " + mac + Named(host) + " -> OFFER " + ip);
            return;
        }
        L("DISCOVER from " + mac + " - every address tried is in use by another device, no offer sent");
        St(mac, xid, host, "POOLFULL", null);
    }

    static string Named(string host) { return host.Length > 0 ? " (" + host + ")" : ""; }

    void CleanExpired()
    {
        var now = DateTime.Now;
        foreach (var k in leases.Where(kv => kv.Value.Expires < now).Select(kv => kv.Key).ToList()) leases.Remove(k);
    }

    bool InPool(IPAddress ip) { uint u = IpUtil.ToU(ip); return u >= s.PoolStart && u <= s.PoolEnd; }

    bool InSubnet(IPAddress ip)
    {
        uint m = IpUtil.ToU(s.Mask);
        return (IpUtil.ToU(ip) & m) == (IpUtil.ToU(s.ServerIp) & m);
    }

    bool IsFree(IPAddress ip, string mac)
    {
        uint u = IpUtil.ToU(ip), m = IpUtil.ToU(s.Mask);
        if (ip.Equals(s.ServerIp) || (s.Gateway != null && ip.Equals(s.Gateway))) return false;
        if ((u & ~m) == 0 || (u & ~m) == ~m) return false;   // network / broadcast address
        foreach (var r in s.Reserved) if (r.Key != mac && r.Value.Equals(ip)) return false;
        foreach (var l in leases.Values) if (l.Ip.Equals(ip) && l.Mac != mac) return false;
        return true;
    }

    bool IsAllowed(string mac, IPAddress ip)
    {
        IPAddress res;
        if (s.Reserved.TryGetValue(mac, out res)) return res.Equals(ip);
        return InPool(ip) && IsFree(ip, mac);
    }

    IPAddress Allocate(string mac, IPAddress requested)
    {
        IPAddress res;
        if (s.Reserved.TryGetValue(mac, out res)) return res;
        Lease cur;
        if (leases.TryGetValue(mac, out cur) && InPool(cur.Ip) && IsFree(cur.Ip, mac)) return cur.Ip;
        if (requested != null && InPool(requested) && IsFree(requested, mac)) return requested;
        for (uint u = s.PoolStart; u <= s.PoolEnd && u >= s.PoolStart; u++)
        {
            var ip = IpUtil.FromU(u);
            if (IsFree(ip, mac)) return ip;
        }
        return null;
    }

    byte[] Build(byte[] req, byte type, IPAddress yiaddr, bool withLease)
    {
        var p = new byte[240];
        p[0] = 2; p[1] = req[1]; p[2] = req[2];
        Array.Copy(req, 4, p, 4, 4);    // xid
        Array.Copy(req, 10, p, 10, 2);  // flags
        if (type == ACK && yiaddr == null) Array.Copy(req, 12, p, 12, 4); // INFORM: echo ciaddr
        if (yiaddr != null) Array.Copy(yiaddr.GetAddressBytes(), 0, p, 16, 4);
        if (type != NAK) Array.Copy(s.ServerIp.GetAddressBytes(), 0, p, 20, 4);
        Array.Copy(req, 24, p, 24, 4);  // giaddr
        Array.Copy(req, 28, p, 28, 16); // chaddr
        p[236] = 99; p[237] = 130; p[238] = 83; p[239] = 99;

        var o = new List<byte>(p);
        Action<byte, byte[]> add = (code, val) => { o.Add(code); o.Add((byte)val.Length); o.AddRange(val); };
        add(53, new[] { type });
        add(54, s.ServerIp.GetAddressBytes());
        if (type != NAK)
        {
            add(1, s.Mask.GetAddressBytes());
            if (s.Gateway != null) add(3, s.Gateway.GetAddressBytes());
            var dns = new List<byte>();
            if (s.Dns1 != null) dns.AddRange(s.Dns1.GetAddressBytes());
            if (s.Dns2 != null) dns.AddRange(s.Dns2.GetAddressBytes());
            if (dns.Count > 0) add(6, dns.ToArray());
            if (s.Domain.Length > 0) add(15, Encoding.ASCII.GetBytes(s.Domain));
            uint bc = (IpUtil.ToU(s.ServerIp) & IpUtil.ToU(s.Mask)) | ~IpUtil.ToU(s.Mask);
            add(28, IpUtil.FromU(bc).GetAddressBytes());
            if (withLease)
            {
                add(51, BE((uint)s.LeaseSeconds));
                add(58, BE((uint)(s.LeaseSeconds / 2)));
                add(59, BE((uint)(s.LeaseSeconds * 7L / 8)));
            }
        }
        o.Add(255);
        while (o.Count < 300) o.Add(0);
        return o.ToArray();
    }

    static byte[] BE(uint v) { return new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v }; }

    // A refusal is always broadcast: the client may not be able to use the address it asked with (RFC 2131, 4.1).
    static IPEndPoint ReplyTo(byte[] req, bool refusal)
    {
        var gi = new byte[4]; Array.Copy(req, 24, gi, 0, 4);
        var ci = new byte[4]; Array.Copy(req, 12, ci, 0, 4);
        if (IpUtil.ToU(new IPAddress(gi)) != 0) return new IPEndPoint(new IPAddress(gi), 67);                 // via relay agent
        if (!refusal && IpUtil.ToU(new IPAddress(ci)) != 0) return new IPEndPoint(new IPAddress(ci), 68);     // renewing client
        return new IPEndPoint(IPAddress.Broadcast, 68);
    }

    void Send(byte[] pkt, byte[] req, bool refusal = false)
    {
        var to = ReplyTo(req, refusal);
        try { udp.Send(pkt, pkt.Length, to); }
        catch (Exception ex) { L("Send failed: " + ex.Message); }
    }
}

