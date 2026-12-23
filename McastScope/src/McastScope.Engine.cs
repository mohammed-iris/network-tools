// McastScope engine: Npcap capture, pcap replay, frame parsing, stream health, control plane, alarms,
// joins, test sender and exports. Written for the C# 5 compiler that ships with Windows.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

// ============================================================ helpers

static class U
{
    public static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static double Now() { return (DateTime.UtcNow - Epoch).TotalSeconds; }

    public static int U16(byte[] d, int o) { return (d[o] << 8) | d[o + 1]; }
    public static uint U32(byte[] d, int o) { return ((uint)d[o] << 24) | ((uint)d[o + 1] << 16) | ((uint)d[o + 2] << 8) | d[o + 3]; }
    public static ulong U64(byte[] d, int o) { return ((ulong)U32(d, o) << 32) | U32(d, o + 4); }
    public static string Ip4(byte[] d, int o) { return d[o] + "." + d[o + 1] + "." + d[o + 2] + "." + d[o + 3]; }
    public static string Ip6(byte[] d, int o)
    {
        var b = new byte[16];
        Buffer.BlockCopy(d, o, b, 0, 16);
        return new IPAddress(b).ToString();
    }
    public static string Mac(byte[] d, int o)
    {
        var sb = new StringBuilder(17);
        for (int i = 0; i < 6; i++) { if (i > 0) sb.Append(':'); sb.Append(d[o + i].ToString("x2")); }
        return sb.ToString();
    }
    public static byte[] Sub(byte[] d, int start, int end)
    {
        if (start < 0) start = 0;
        if (end > d.Length) end = d.Length;
        if (end <= start) return new byte[0];
        var r = new byte[end - start];
        Buffer.BlockCopy(d, start, r, 0, r.Length);
        return r;
    }

    public static bool IsLinkLocalGroup(string g)
    {
        IPAddress a;
        if (!IPAddress.TryParse(g, out a)) return false;
        var b = a.GetAddressBytes();
        if (b.Length == 4) return b[0] == 224 && b[1] == 0 && b[2] == 0;
        if (a.IsIPv6LinkLocal) return true;
        return b[0] == 0xFF && (b[1] & 0x0F) == 2;
    }

    // returns { hops, initial TTL guess }
    public static int[] HopEstimate(int ttl)
    {
        foreach (int c in new[] { 1, 32, 64, 128, 255 }) if (ttl <= c) return new[] { c - ttl, c };
        return new[] { 0, 255 };
    }

    public static string Rate(double b)
    {
        if (b >= 1e9) return (b / 1e9).ToString("0.00") + " G";
        if (b >= 1e6) return (b / 1e6).ToString("0.00") + " M";
        if (b >= 1e3) return (b / 1e3).ToString("0.0") + " k";
        return Math.Round(b).ToString("0") + " ";
    }
    public static string Num(double n)
    {
        if (n >= 1e6) return (n / 1e6).ToString("0.0") + "M";
        if (n >= 1e4) return (n / 1e3).ToString("0") + "k";
        return Math.Round(n).ToString("0");
    }
    public static string Ago(double s)
    {
        if (s < 0 || double.IsNaN(s)) return "-";
        if (s < 1) return "now";
        if (s < 60) return Math.Round(s) + "s";
        if (s < 3600) return Math.Round(s / 60) + "m";
        return Math.Round(s / 3600) + "h";
    }
    public static string Clock(double t) { return Epoch.AddSeconds(t).ToLocalTime().ToString("HH:mm:ss"); }
    public static string R1(double v) { return Math.Round(v, 1).ToString("0.#"); }
}

class Net
{
    public byte[] Addr;
    public int Prefix, Version;
    public string Text;

    public static Net Parse(string cidr)
    {
        cidr = (cidr ?? "").Trim();
        string ip = cidr;
        int prefix = -1;
        int slash = cidr.IndexOf('/');
        if (slash >= 0) { ip = cidr.Substring(0, slash); prefix = int.Parse(cidr.Substring(slash + 1)); }
        IPAddress a;
        if (!IPAddress.TryParse(ip, out a)) throw new FormatException("'" + cidr + "' is not a valid address or network");
        var b = a.GetAddressBytes();
        int bits = b.Length * 8;
        if (prefix < 0) prefix = bits;
        if (prefix > bits) throw new FormatException("prefix length too long in '" + cidr + "'");
        for (int i = 0; i < b.Length; i++)
        {
            int keep = Math.Max(0, Math.Min(8, prefix - i * 8));
            b[i] &= (byte)(0xFF << (8 - keep));
        }
        return new Net { Addr = b, Prefix = prefix, Version = b.Length == 4 ? 4 : 6, Text = new IPAddress(b) + "/" + prefix };
    }

    public static Net FromMask(IPAddress ip, IPAddress mask)
    {
        var m = mask.GetAddressBytes();
        int p = 0;
        foreach (var x in m) for (int i = 7; i >= 0; i--) if ((x >> i & 1) == 1) p++;
        return Parse(ip + "/" + p);
    }

    public bool Contains(IPAddress a)
    {
        var b = a.GetAddressBytes();
        if (b.Length != Addr.Length) return false;
        for (int i = 0; i < b.Length; i++)
        {
            int keep = Math.Max(0, Math.Min(8, Prefix - i * 8));
            byte mask = (byte)(0xFF << (8 - keep));
            if ((b[i] & mask) != Addr[i]) return false;
        }
        return true;
    }
    public bool Contains(string ip) { IPAddress a; return IPAddress.TryParse(ip, out a) && Contains(a); }
    public override string ToString() { return Text; }
}

// ============================================================ labels and vendors

class LabelDef
{
    public string Cidr, Name, Cat;
    public int Port;          // 0 = any port
    public bool User;
    public Net Net;
}

static class Known
{
    static readonly string[][] Builtin =
    {
        new[] { "224.0.0.1/32", "", "All hosts (IGMP queries)", "control" },
        new[] { "224.0.0.2/32", "", "All routers / HSRPv1", "control" },
        new[] { "224.0.0.5/32", "", "OSPF AllSPFRouters", "control" },
        new[] { "224.0.0.6/32", "", "OSPF AllDRouters", "control" },
        new[] { "224.0.0.9/32", "", "RIPv2", "control" },
        new[] { "224.0.0.10/32", "", "EIGRP", "control" },
        new[] { "224.0.0.13/32", "", "PIM routers", "control" },
        new[] { "224.0.0.18/32", "", "VRRP", "control" },
        new[] { "224.0.0.22/32", "", "IGMPv3 reports", "control" },
        new[] { "224.0.0.102/32", "", "HSRPv2 / GLBP", "control" },
        new[] { "224.0.0.251/32", "", "mDNS", "discovery" },
        new[] { "224.0.0.252/32", "", "LLMNR", "discovery" },
        new[] { "224.0.1.1/32", "", "NTP", "service" },
        new[] { "224.0.1.129/32", "", "PTP (IEEE 1588)", "service" },
        new[] { "224.0.1.130/30", "", "PTP (IEEE 1588)", "service" },
        new[] { "224.0.23.12/32", "3671", "KNXnet/IP routing", "building" },
        new[] { "224.0.23.12/32", "", "KNXnet/IP", "building" },
        new[] { "239.255.255.250/32", "1900", "SSDP / UPnP", "discovery" },
        new[] { "239.255.255.250/32", "3702", "WS-Discovery (ONVIF cameras)", "discovery" },
        new[] { "239.255.255.253/32", "", "SLP", "discovery" },
        new[] { "239.255.255.255/32", "9875", "SAP (stream announcements)", "media" },
        new[] { "239.69.0.0/16", "", "AES67 / Dante audio", "media" },
        new[] { "232.0.0.0/8", "", "SSM range", "scope" },
        new[] { "239.192.0.0/14", "", "Org-local scope", "scope" },
        new[] { "239.0.0.0/8", "", "Admin-scoped", "scope" },
        new[] { "224.0.0.0/24", "", "Link-local control", "control" },
        new[] { "ff02::1/128", "", "All nodes (MLD queries)", "control" },
        new[] { "ff02::2/128", "", "All routers", "control" },
        new[] { "ff02::5/128", "", "OSPFv3", "control" },
        new[] { "ff02::d/128", "", "PIM routers", "control" },
        new[] { "ff02::16/128", "", "MLDv2 reports", "control" },
        new[] { "ff02::fb/128", "", "mDNS", "discovery" },
        new[] { "ff02::1:3/128", "", "LLMNR", "discovery" },
        new[] { "ff02::c/128", "", "SSDP", "discovery" },
        new[] { "ff02::1:2/128", "", "DHCPv6", "service" },
        new[] { "ff02::1:ff00:0/104", "", "Solicited-node (NDP)", "control" },
    };

    public static readonly List<LabelDef> BuiltinLabels = Builtin.Select(x => new LabelDef
    {
        Cidr = x[0], Port = x[1] == "" ? 0 : int.Parse(x[1]), Name = x[2], Cat = x[3], Net = Net.Parse(x[0])
    }).ToList();

    static readonly Dictionary<string, string> Oui = new Dictionary<string, string>
    {
        { "00:00:0c", "Cisco" }, { "00:00:5e", "IANA (VRRP virtual)" }, { "00:40:8c", "Axis" }, { "ac:cc:8e", "Axis" },
        { "b8:a4:4f", "Axis" }, { "44:19:b6", "Hikvision" }, { "bc:ad:28", "Hikvision" }, { "c0:56:e3", "Hikvision" },
        { "4c:bd:8f", "Hikvision" }, { "3c:ef:8c", "Dahua" }, { "90:02:a9", "Dahua" }, { "e0:50:8b", "Dahua" },
        { "00:0c:29", "VMware" }, { "00:50:56", "VMware" }, { "08:00:27", "VirtualBox" }, { "00:15:5d", "Hyper-V" },
        { "00:09:0f", "Fortinet" }, { "90:6c:ac", "Fortinet" }, { "70:4c:a5", "Fortinet" }, { "00:24:6c", "Aruba" },
        { "94:b4:0f", "Aruba" }, { "00:e0:fc", "Huawei" }, { "00:24:e9", "Samsung" }, { "00:1b:21", "Intel" },
        { "3c:fd:fe", "Intel" }, { "a0:36:9f", "Intel" }, { "00:e0:4c", "Realtek" }, { "52:54:00", "QEMU/KVM" },
        { "b8:27:eb", "Raspberry Pi" }, { "dc:a6:32", "Raspberry Pi" }, { "e4:5f:01", "Raspberry Pi" },
        { "24:0a:c4", "Espressif" }, { "30:ae:a4", "Espressif" }, { "00:05:85", "Juniper" }, { "00:1c:73", "Arista" },
        { "00:1e:bd", "Cisco" }, { "00:17:94", "Cisco" }, { "70:ca:9b", "Cisco" }, { "f0:9f:c2", "Ubiquiti" },
        { "24:5a:4c", "Ubiquiti" }, { "78:8a:20", "Ubiquiti" }, { "50:c7:bf", "TP-Link" }, { "98:da:c4", "TP-Link" },
        { "00:1d:c1", "Audinate (Dante)" }, { "00:0e:dd", "Shure" }, { "00:1b:63", "Apple" }, { "a4:83:e7", "Apple" },
        { "f0:18:98", "Apple" }, { "00:0d:b9", "PC Engines" }, { "00:10:18", "Broadcom" }, { "00:90:0b", "Lanner" },
        { "00:a0:c9", "Intel" }, { "00:16:3e", "Xen" }, { "00:1a:a0", "Dell" }, { "f8:bc:12", "Dell" }, { "00:25:90", "Supermicro" },
        { "3c:ec:ef", "Supermicro" }, { "00:11:32", "Synology" }, { "00:08:9b", "QNAP" }, { "24:5e:be", "QNAP" },
        { "00:1f:12", "Juniper" }, { "00:23:9c", "Juniper" }, { "88:e0:f3", "Juniper" }, { "28:8a:1c", "Juniper" },
        { "00:04:96", "Extreme" }, { "00:e0:2b", "Extreme" }, { "00:01:e8", "Force10/Dell" }, { "00:1e:c9", "Dell" },
        { "00:0b:82", "Grandstream" }, { "00:04:13", "Snom" }, { "00:15:65", "Yealink" }, { "80:5e:c0", "Yealink" },
        { "00:0f:e2", "H3C" }, { "00:23:89", "H3C" }, { "00:1e:67", "Intel" }, { "00:0a:f7", "Broadcom" },
    };

    static Dictionary<string, string> manuf;

    // Uses Wireshark's vendor list too, when Wireshark is installed.
    public static void LoadManuf()
    {
        var d = new Dictionary<string, string>();
        try
        {
            foreach (var path in new[] { @"C:\Program Files\Wireshark\manuf", @"C:\Program Files\Wireshark\manuf.txt" })
            {
                if (!File.Exists(path)) continue;
                foreach (var line in File.ReadLines(path))
                {
                    if (line.Length < 10 || line[0] == '#' || line[8] != '\t') continue;
                    var parts = line.Split('\t');
                    if (parts.Length < 2 || parts[0].Contains("/")) continue;
                    d[parts[0].ToLowerInvariant().Replace('-', ':')] = parts[1].Trim();
                }
                break;
            }
        }
        catch { }
        manuf = d;
    }

    public static string Vendor(string mac)
    {
        if (string.IsNullOrEmpty(mac) || mac.Length < 8) return "";
        if (mac.StartsWith("00:00:0c:07:ac") || mac.StartsWith("00:00:0c:9f:f")) return "HSRP virtual MAC";
        if (mac.StartsWith("00:00:5e:00:01") || mac.StartsWith("00:00:5e:00:02")) return "VRRP virtual MAC";
        string k = mac.Substring(0, 8);
        string v;
        var m = manuf;
        if (m != null && m.TryGetValue(k, out v)) return v;
        return Oui.TryGetValue(k, out v) ? v : "";
    }
}

// ============================================================ data

class MctInfo { public int InitTtl, Hops; public double LatencyMs = double.NaN; public string Sender = ""; }

class McStream
{
    public string Key, Src, Group;
    public int Af, Proto, Sport, Dport;
    public string Mac = "";
    public int Vlan = -1;
    public double First, Last;
    public long Pkts, Bytes, WinPkts, WinBytes;
    public double Pps, Bps, PeakPps;
    public int TtlMin = 255, TtlMax, TtlLast;
    public string Kind = "";
    public bool HasSsrc;
    public uint Ssrc;
    public int RtpPt = -1, RtpSeq = -1;
    public long Loss, Reorder, Dup, CcErr;
    public readonly Dictionary<int, int> TsCc = new Dictionary<int, int>();
    public double LastArrival = -1, LastDelta = -1, Jitter, MaxGap;
    public MctInfo Mct;
    public long MctSeq = -1;
    public bool Stopped;
    public int Stops;
    public string Label = "", Category = "";
}

class Querier
{
    public string Ip, Mac;
    public int Family, Version, Count, Gsq, Qqic = -1;
    public double First, Last = -1, Interval = -1, MaxResp;
}

class IgmpGroup
{
    public string Group, Version, Mode = "ASM";
    public double First, LastReport = -1, LastLeave = -1;
    public readonly Dictionary<string, double> Reporters = new Dictionary<string, double>();
    public readonly List<string> Sources = new List<string>();
    public int Leaves;
}

class PimInfo { public uint DrPrio = 1; public int Holdtime = 105, Hellos; public long GenId = -1; public double Last; }
class OspfInfo { public string Rid = "", Area = "", Dr = "", Bdr = ""; public int Ver, Hello = -1, Prio = -1; public long Dead = -1; public double Last; }
class VrrpInfo { public int Ver, Vrid, Prio; public List<string> Vips = new List<string>(); public double Last; public string State = "Master"; }
class HsrpInfo { public int Ver, Group; public long Prio; public string State = "", Vip = ""; public double Last; }

class Router
{
    public string Ip, Mac = "";
    public readonly List<string> Protos = new List<string>();
    public double First, Last;
    public PimInfo Pim;
    public OspfInfo Ospf;
    public VrrpInfo Vrrp;
    public HsrpInfo Hsrp;
}

class McEvent { public long Seq; public double T; public string Level, Kind, Text; }
class Msg { public string Key = "", Level, Text; public Msg(string level, string text) { Level = level; Text = text; } }
class Frame { public double T; public byte[] Data; public int LinkType; }
class Verdict { public string Kind = "unknown", Why = ""; public int Hops = -1; }

class LocalInfo
{
    public string Iface = "", Ip = "", Mac = "";
    public int Index = -1, Index6 = 0;
    public List<Net> Nets = new List<Net>();
}

class CaptureState
{
    public bool Running;
    public string Iface = "", Filter = "", Error = "", Mode = "idle";
    public double Started;
}

class JoinEntry { public string Group, Source; public Socket Sock; }

// ============================================================ engine

class Engine
{
    public const string DefaultBpf = "ip multicast or ip6 multicast";
    const int RingFrames = 20000;
    const int MaxEntries = 20000;        // most streams, groups, routers or queriers kept; a flood cannot fill the memory
    static readonly byte[] Magic = Encoding.ASCII.GetBytes("MCT1");
    public const int MctSize = 21;   // magic(4) initial TTL(1) seq(4) send time ns(8) sender IPv4(4)

    public readonly object Lock = new object();
    public Dictionary<string, McStream> Streams;
    public Dictionary<string, Querier> Queriers;
    public Dictionary<string, IgmpGroup> Groups;
    public Dictionary<string, Router> Routers;
    public List<McEvent> Events;
    public Queue<Frame> Ring;
    public List<double[]> Hist;          // { time, pps, bps }
    public List<Msg> Alarms;
    HashSet<string> alarmKeys, fullTables;
    public long TotalPkts, TotalBytes, NonMcast, Malformed;
    long winPkts, winBytes;
    public double CurPps, CurBps, Started;
    double lastTick;
    long eventSeq;
    public int Generation;               // bumps on every reset, so the UI knows to rebuild

    public LocalInfo Local = new LocalInfo();
    public CaptureState Cap = new CaptureState();
    public readonly Dictionary<string, JoinEntry> ToolJoins = new Dictionary<string, JoinEntry>();
    public HashSet<string> OsJoins = new HashSet<string>();
    public Sender Sender;
    public double StopSecs = 5, StormPps = 20000;
    public List<LabelDef> UserLabels = new List<LabelDef>();
    public string LabelsFile;
    readonly Dictionary<string, string[]> labelCache = new Dictionary<string, string[]>();

    public Engine() { Reset(); }

    public void Reset()
    {
        lock (Lock)
        {
            Streams = new Dictionary<string, McStream>();
            Queriers = new Dictionary<string, Querier>();
            Groups = new Dictionary<string, IgmpGroup>();
            Routers = new Dictionary<string, Router>();
            Events = new List<McEvent>();
            Ring = new Queue<Frame>();
            Hist = new List<double[]>();
            Alarms = new List<Msg>();
            alarmKeys = new HashSet<string>();
            fullTables = new HashSet<string>();
            TotalPkts = TotalBytes = NonMcast = Malformed = winPkts = winBytes = 0;
            CurPps = CurBps = 0;
            Started = lastTick = U.Now();
            Generation++;
        }
    }

    // ------------------------------------------------------------ labels

    public void LoadLabels()
    {
        var list = new List<LabelDef>();
        try
        {
            if (File.Exists(LabelsFile))
                foreach (var line in File.ReadAllLines(LabelsFile))
                {
                    var p = line.Split('|');
                    if (p.Length < 3) continue;
                    try { list.Add(new LabelDef { Cidr = p[0], Port = p[1] == "" ? 0 : int.Parse(p[1]), Name = p[2], Cat = "user", User = true, Net = Net.Parse(p[0]) }); }
                    catch { }
                }
        }
        catch { }
        lock (Lock) { UserLabels = list; Relabel(); }
    }

    public void SaveLabels()
    {
        try { File.WriteAllLines(LabelsFile, UserLabels.Select(l => l.Cidr + "|" + (l.Port == 0 ? "" : l.Port.ToString()) + "|" + l.Name)); }
        catch (Exception e) { Event("warn", "Could not save labels: " + e.Message, "info"); }
    }

    public void AddLabel(string cidr, string port, string name)
    {
        cidr = cidr.Trim();
        if (!cidr.Contains("/")) cidr += cidr.Contains(":") ? "/128" : "/32";
        var net = Net.Parse(cidr);
        int p = string.IsNullOrWhiteSpace(port) ? 0 : int.Parse(port.Trim());
        if (p < 0 || p > 65535) throw new FormatException("port must be 0-65535");
        lock (Lock)
        {
            UserLabels.Add(new LabelDef { Cidr = net.Text, Port = p, Name = string.IsNullOrWhiteSpace(name) ? net.Text : name.Trim(), Cat = "user", User = true, Net = net });
            SaveLabels();
            Relabel();
        }
    }

    public void RemoveLabel(int i)
    {
        lock (Lock)
        {
            if (i < 0 || i >= UserLabels.Count) return;
            UserLabels.RemoveAt(i);
            SaveLabels();
            Relabel();
        }
    }

    void Relabel()
    {
        labelCache.Clear();
        foreach (var s in Streams.Values) { var l = LabelFor(s.Group, s.Dport); s.Label = l[0]; s.Category = l[1]; }
    }

    // returns { name, category }
    public string[] LabelFor(string group, int port)
    {
        string key = group + "|" + port;
        string[] hit;
        if (labelCache.TryGetValue(key, out hit)) return hit;
        IPAddress a;
        string[] res = { "", "" };
        if (IPAddress.TryParse(group, out a))
        {
            int bestScore = -1;
            foreach (var list in new[] { UserLabels, Known.BuiltinLabels })
                foreach (var l in list)
                {
                    if (!l.Net.Contains(a)) continue;
                    if (l.Port != 0 && l.Port != port) continue;
                    int score = (l.User ? 100000 : 0) + (l.Port != 0 ? 1000 : 0) + l.Net.Prefix;
                    if (score > bestScore) { bestScore = score; res = new[] { l.Name, l.Cat }; }
                }
        }
        labelCache[key] = res;
        return res;
    }

    // ------------------------------------------------------------ events

    public void Event(string level, string text, string kind)
    {
        lock (Lock)
        {
            Events.Insert(0, new McEvent { Seq = ++eventSeq, T = U.Now(), Level = level, Kind = kind, Text = text });
            if (Events.Count > 1000) Events.RemoveAt(Events.Count - 1);
        }
    }

    // True when a table is full. The first time, an event says so.
    bool Full(int count, string what)
    {
        if (count < MaxEntries) return false;
        if (fullTables.Add(what)) Event("warn", "More than " + MaxEntries.ToString("#,0") + " " + what + ": new ones are counted but not listed", "capture");
        return true;
    }

    // ------------------------------------------------------------ frame parsing

    public void HandleFrame(byte[] data, double now, int linktype)
    {
        try { Handle(data, now, linktype); }
        catch (Exception) { lock (Lock) Malformed++; }   // never let a bad frame stop the capture
    }

    void Handle(byte[] d, double now, int linktype)
    {
        int vlan = -1, etype, off;
        string smac = "";
        if (linktype == 113)        // Linux cooked capture
        {
            if (d.Length < 16) return;
            if (U16(d, 4) == 6) smac = U.Mac(d, 6);
            etype = U16(d, 14);
            off = 16;
        }
        else if (linktype == 101 || linktype == 12 || linktype == 228 || linktype == 229)   // raw IP
        {
            if (d.Length < 1) return;
            etype = (d[0] >> 4) == 6 ? 0x86DD : 0x0800;
            off = 0;
        }
        else
        {
            if (d.Length < 14) return;
            smac = U.Mac(d, 6);
            etype = U16(d, 12);
            off = 14;
            while ((etype == 0x8100 || etype == 0x88A8) && d.Length >= off + 4)
            {
                int tci = U16(d, off);
                etype = U16(d, off + 2);
                if (vlan < 0) vlan = tci & 0x0FFF;
                off += 4;
            }
        }
        lock (Lock)
        {
            long before = TotalPkts;
            if (etype == 0x0800) Ipv4(d, off, smac, vlan, now);
            else if (etype == 0x86DD) Ipv6(d, off, smac, vlan, now);
            else NonMcast++;
            if (TotalPkts != before)
            {
                Ring.Enqueue(new Frame { T = now, Data = d, LinkType = linktype == 0 ? 1 : linktype });
                while (Ring.Count > RingFrames) Ring.Dequeue();
            }
        }
    }

    static int U16(byte[] d, int o) { return U.U16(d, o); }

    void Ipv4(byte[] d, int off, string smac, int vlan, double now)
    {
        if (d.Length < off + 20) return;
        int ihl = (d[off] & 0x0F) * 4;
        int tot = U16(d, off + 2);
        int ttl = d[off + 8];
        int proto = d[off + 9];
        if (!(d[off + 16] >= 224 && d[off + 16] <= 239)) { NonMcast++; return; }
        string src = U.Ip4(d, off + 12), dst = U.Ip4(d, off + 16);
        int frag = U16(d, off + 6) & 0x1FFF;
        int end = tot > 0 ? Math.Min(d.Length, off + tot) : d.Length;
        byte[] pl = U.Sub(d, off + ihl, end);
        int size = end - off;
        TotalPkts++; TotalBytes += size; winPkts++; winBytes += size;

        if (proto == 2) { Igmp(pl, src, dst, smac, now); return; }
        if (proto == 103) { Pim(pl, src, smac, now); return; }
        if (proto == 89) { Ospf(pl, src, smac, now); return; }
        if (proto == 112) { Vrrp(pl, src, smac, now); return; }

        int sport = 0, dport = 0;
        byte[] payload = new byte[0];
        if (proto == 17 && pl.Length >= 8 && frag == 0)
        {
            sport = U16(pl, 0); dport = U16(pl, 2);
            payload = U.Sub(pl, 8, pl.Length);
            if (dport == 1985 && (dst == "224.0.0.2" || dst == "224.0.0.102")) Hsrp(payload, src, smac, dst, now);
        }
        StreamPacket(4, src, dst, proto, sport, dport, smac, vlan, ttl, size, payload, now);
    }

    void Ipv6(byte[] d, int off, string smac, int vlan, double now)
    {
        if (d.Length < off + 40) return;
        int plen = U16(d, off + 4);
        int nh = d[off + 6];
        int hlim = d[off + 7];
        if (d[off + 24] != 0xFF) { NonMcast++; return; }
        string src = U.Ip6(d, off + 8), dst = U.Ip6(d, off + 24);
        int p = off + 40;
        int end = Math.Min(d.Length, p + plen);
        int guard = 0;
        while ((nh == 0 || nh == 43 || nh == 60) && p + 2 <= end && guard < 5)   // skip extension headers
        {
            int hlen = (d[p + 1] + 1) * 8;
            nh = d[p];
            p += hlen;
            guard++;
        }
        byte[] pl = U.Sub(d, p, end);
        int size = 40 + plen;
        TotalPkts++; TotalBytes += size; winPkts++; winBytes += size;
        if (nh == 58 && pl.Length > 0 && (pl[0] == 130 || pl[0] == 131 || pl[0] == 132 || pl[0] == 143)) { Mld(pl, src, smac, now); return; }
        if (nh == 103) { Pim(pl, src, smac, now); return; }
        int sport = 0, dport = 0;
        byte[] payload = new byte[0];
        if (nh == 17 && pl.Length >= 8) { sport = U16(pl, 0); dport = U16(pl, 2); payload = U.Sub(pl, 8, pl.Length); }
        StreamPacket(6, src, dst, nh, sport, dport, smac, vlan, hlim, size, payload, now);
    }

    // ------------------------------------------------------------ streams

    void StreamPacket(int af, string src, string group, int proto, int sport, int dport, string smac, int vlan, int ttl, int size, byte[] payload, double now)
    {
        string key = af + "|" + src + "|" + group + "|" + proto + "|" + sport + "|" + dport;
        McStream s;
        if (!Streams.TryGetValue(key, out s))
        {
            if (Full(Streams.Count, "streams")) return;
            s = new McStream { Key = key, Af = af, Src = src, Group = group, Proto = proto, Sport = sport, Dport = dport, First = now, Last = now };
            var l = LabelFor(group, dport);
            s.Label = l[0]; s.Category = l[1];
            Streams[key] = s;
            if (s.Category != "control" && s.Category != "discovery")
            {
                string v = Known.Vendor(smac);
                Event("info", "New stream " + group + ":" + dport + " from " + src + " (" + (v != "" ? v : smac) + ")" + (s.Label != "" ? " [" + s.Label + "]" : ""), "stream");
            }
        }
        else if (s.Stopped)
        {
            s.Stopped = false;
            Event("ok", "Stream resumed " + group + ":" + dport + " from " + src + " after " + (now - s.Last).ToString("0.0") + "s", "stream");
        }
        if (s.LastArrival >= 0)
        {
            double delta = now - s.LastArrival;
            if (delta > s.MaxGap && s.Pkts > 10) s.MaxGap = delta;
            if (s.LastDelta >= 0) s.Jitter += (Math.Abs(delta - s.LastDelta) - s.Jitter) / 16.0;
            s.LastDelta = delta;
        }
        s.LastArrival = now;
        s.Last = now;
        s.Pkts++; s.Bytes += size; s.WinPkts++; s.WinBytes += size;
        s.Mac = smac; s.Vlan = vlan;
        s.TtlLast = ttl;
        s.TtlMin = Math.Min(s.TtlMin, ttl);
        s.TtlMax = Math.Max(s.TtlMax, ttl);
        if (proto == 17 && payload.Length > 0) Payload(s, payload, ttl, now);
    }

    void Payload(McStream s, byte[] p, int ttl, double now)
    {
        // McastScope test sender packet
        if (p.Length >= MctSize && p[0] == Magic[0] && p[1] == Magic[1] && p[2] == Magic[2] && p[3] == Magic[3])
        {
            int initTtl = p[4];
            uint seq = U.U32(p, 5);
            ulong tsNs = U.U64(p, 9);
            s.Kind = "McastScope test";
            double lat = (now * 1e9 - tsNs) / 1e6;
            s.Mct = new MctInfo { InitTtl = initTtl, Hops = Math.Max(0, initTtl - ttl), LatencyMs = (lat > -1000 && lat < 60000) ? Math.Round(lat, 3) : double.NaN, Sender = U.Ip4(p, 17) };
            if (s.MctSeq >= 0)
            {
                uint gap = unchecked(seq - (uint)s.MctSeq);
                if (gap == 0) s.Dup++;
                else if (gap < 0x80000000u) s.Loss += gap - 1;
                else s.Reorder++;
            }
            if (s.MctSeq < 0 || unchecked(seq - (uint)s.MctSeq) < 0x80000000u) s.MctSeq = seq;
            return;
        }
        int tsOff = -1;
        if (p.Length >= 12 && (p[0] >> 6) == 2)      // RTP?
        {
            int pt = p[1] & 0x7F;
            if (!(pt >= 72 && pt <= 76))               // not RTCP
            {
                int cc = p[0] & 0x0F;
                int seq = U16(p, 2);
                uint ssrc = U.U32(p, 8);
                if (!s.HasSsrc || s.Ssrc != ssrc) { s.HasSsrc = true; s.Ssrc = ssrc; s.RtpSeq = -1; }
                s.RtpPt = pt;
                if (s.RtpSeq >= 0)
                {
                    int gap = (seq - s.RtpSeq) & 0xFFFF;
                    if (gap == 0) s.Dup++;
                    else if (gap < 0x8000) { if (gap > 1) s.Loss += gap - 1; s.RtpSeq = seq; }
                    else s.Reorder++;
                }
                else s.RtpSeq = seq;
                int hdr = 12 + cc * 4;
                if ((p[0] & 0x10) != 0 && p.Length >= hdr + 4) hdr += 4 + U16(p, hdr + 2) * 4;   // extension
                s.Kind = "RTP";
                if (pt == 33 || (p.Length > hdr && p[hdr] == 0x47 && (p.Length - hdr) % 188 == 0)) { tsOff = hdr; s.Kind = "RTP / MPEG-TS"; }
            }
        }
        if (tsOff < 0 && p.Length >= 188 && p[0] == 0x47 && p.Length % 188 == 0) { tsOff = 0; s.Kind = "MPEG-TS"; }
        if (tsOff >= 0) MpegTs(s, p, tsOff);
        else if (s.Kind == "")
        {
            switch (s.Dport)
            {
                case 3671: s.Kind = (p.Length >= 6 && p[0] == 0x06) ? "KNXnet/IP" : "UDP"; break;
                case 5353: s.Kind = "mDNS"; break;
                case 1900: s.Kind = "SSDP"; break;
                case 3702: s.Kind = "WS-Discovery"; break;
                case 5355: s.Kind = "LLMNR"; break;
                case 319: case 320: s.Kind = "PTP"; break;
                case 123: s.Kind = "NTP"; break;
                case 9875: s.Kind = "SAP"; break;
                case 1985: s.Kind = "HSRP"; break;
                case 520: s.Kind = "RIP"; break;
                default: s.Kind = "UDP"; break;
            }
        }
    }

    static void MpegTs(McStream s, byte[] p, int off)
    {
        for (int i = off; i <= p.Length - 188; i += 188)
        {
            if (p[i] != 0x47) { s.CcErr++; break; }
            int pid = ((p[i + 1] & 0x1F) << 8) | p[i + 2];
            if (pid == 0x1FFF) continue;
            int afc = (p[i + 3] >> 4) & 0x3;
            int cc = p[i + 3] & 0x0F;
            if ((afc & 1) == 0) continue;
            int last;
            if (s.TsCc.TryGetValue(pid, out last) && cc != last && cc != ((last + 1) & 0x0F)) s.CcErr++;
            s.TsCc[pid] = cc;
        }
    }

    // ------------------------------------------------------------ routers

    Router SeeRouter(string ip, string mac, double now, string proto)
    {
        Router r;
        if (!Routers.TryGetValue(ip, out r))
        {
            r = new Router { Ip = ip, Mac = mac, First = now, Last = now };
            if (Full(Routers.Count, "routers")) return r;
            Routers[ip] = r;
            Event("info", "Router/gateway seen: " + ip + " (" + mac + ", " + Known.Vendor(mac) + ") via " + proto, "router");
        }
        if (!r.Protos.Contains(proto)) r.Protos.Add(proto);
        if (proto != "VRRP" && proto != "HSRP") r.Mac = mac;   // those may use virtual MACs
        r.Last = now;
        return r;
    }

    // ------------------------------------------------------------ IGMP / MLD

    void Igmp(byte[] p, string src, string dst, string smac, double now)
    {
        if (p.Length < 8) return;
        int t = p[0];
        if (t == 0x11)
        {
            string group = U.Ip4(p, 4);
            int ver, qqic = -1, nsrc = 0;
            if (p.Length >= 12) { ver = 3; qqic = p[9]; nsrc = U16(p, 10); }
            else ver = p[1] != 0 ? 2 : 1;
            Querier q;
            if (!Queriers.TryGetValue(src, out q))
            {
                if (Full(Queriers.Count, "queriers")) return;
                q = new Querier { Ip = src, Mac = smac, Family = 4, Version = ver, First = now, MaxResp = p[1] / 10.0, Qqic = qqic };
                Queriers[src] = q;
                string v = Known.Vendor(smac);
                Event("info", "IGMPv" + ver + " querier seen: " + src + " (" + (v != "" ? v : smac) + ")", "igmp");
                if (Queriers.Values.Count(x => x.Family == 4) > 1) Event("info", "Multiple IGMP queriers seen - lowest IP wins the election", "igmp");
            }
            q.Version = ver;
            q.Mac = smac;
            if (group == "0.0.0.0")
            {
                if (q.Last >= 0)
                {
                    double dt = now - q.Last;
                    if (dt > 1) q.Interval = q.Interval < 0 ? dt : Math.Round(q.Interval * 0.7 + dt * 0.3, 1);
                }
                q.Last = now;
                q.Count++;
                q.MaxResp = p[1] / 10.0;
                q.Qqic = qqic;
            }
            else
            {
                q.Gsq++;
                Event("info", "Group-specific query from " + src + " for " + group + (nsrc > 0 ? " (" + nsrc + " sources)" : "") + " - usually follows a Leave", "igmp");
            }
            return;
        }
        if (t == 0x12 || t == 0x16) Member(U.Ip4(p, 4), src, now, t == 0x12 ? "v1" : "v2", "join", new List<string>(), false);
        else if (t == 0x17) Member(U.Ip4(p, 4), src, now, "v2", "leave", new List<string>(), false);
        else if (t == 0x22)
        {
            int n = U16(p, 6);
            int i = 8;
            for (int k0 = 0; k0 < n; k0++)
            {
                if (i + 8 > p.Length) break;
                int rtype = p[i], aux = p[i + 1], nsrc = U16(p, i + 2);
                string group = U.Ip4(p, i + 4);
                var srcs = new List<string>();
                for (int k = 0; k < nsrc; k++) if (i + 12 + k * 4 <= p.Length) srcs.Add(U.Ip4(p, i + 8 + k * 4));
                i += 8 + nsrc * 4 + aux * 4;
                if (rtype == 2 || rtype == 4) Member(group, src, now, "v3", "join", srcs, true);       // IS_EX / TO_EX: ASM join
                else if (rtype == 1 || rtype == 5) { if (srcs.Count > 0) Member(group, src, now, "v3", "join", srcs, false); }   // IS_IN / ALLOW: SSM
                else if (rtype == 3) Member(group, src, now, "v3", srcs.Count > 0 ? "join" : "leave", srcs, false);             // TO_IN
                else if (rtype == 6) Member(group, src, now, "v3", "block", srcs, false);
            }
        }
    }

    void Mld(byte[] p, string src, string smac, double now)
    {
        int t = p[0];
        if (t == 130 && p.Length >= 24)
        {
            string group = U.Ip6(p, 8);
            int ver = p.Length >= 28 ? 2 : 1;
            Querier q;
            if (!Queriers.TryGetValue(src, out q))
            {
                if (Full(Queriers.Count, "queriers")) return;
                q = new Querier { Ip = src, Mac = smac, Family = 6, Version = ver, First = now, MaxResp = U16(p, 4) / 1000.0, Qqic = ver == 2 ? p[25] : -1 };
                Queriers[src] = q;
                Event("info", "MLDv" + ver + " querier seen: " + src, "igmp");
            }
            if (group == "::")
            {
                if (q.Last >= 0)
                {
                    double dt = now - q.Last;
                    if (dt > 1) q.Interval = q.Interval < 0 ? dt : Math.Round(q.Interval * 0.7 + dt * 0.3, 1);
                }
                q.Last = now;
                q.Count++;
            }
            else q.Gsq++;
        }
        else if (t == 131 && p.Length >= 24) Member(U.Ip6(p, 8), src, now, "MLDv1", "join", new List<string>(), false);
        else if (t == 132 && p.Length >= 24) Member(U.Ip6(p, 8), src, now, "MLDv1", "leave", new List<string>(), false);
        else if (t == 143 && p.Length >= 8)
        {
            int n = U16(p, 6);
            int i = 8;
            for (int k0 = 0; k0 < n; k0++)
            {
                if (i + 20 > p.Length) break;
                int rtype = p[i], aux = p[i + 1], nsrc = U16(p, i + 2);
                string group = U.Ip6(p, i + 4);
                var srcs = new List<string>();
                for (int k = 0; k < nsrc; k++) if (i + 36 + k * 16 <= p.Length) srcs.Add(U.Ip6(p, i + 20 + k * 16));
                i += 20 + nsrc * 16 + aux * 4;
                if (rtype == 2 || rtype == 4) Member(group, src, now, "MLDv2", "join", srcs, true);
                else if ((rtype == 1 || rtype == 5) && srcs.Count > 0) Member(group, src, now, "MLDv2", "join", srcs, false);
                else if (rtype == 3) Member(group, src, now, "MLDv2", srcs.Count > 0 ? "join" : "leave", srcs, false);
                else if (rtype == 6) Member(group, src, now, "MLDv2", "block", srcs, false);
            }
        }
    }

    void Member(string group, string host, double now, string ver, string action, List<string> srcs, bool exclude)
    {
        IgmpGroup g;
        if (!Groups.TryGetValue(group, out g))
        {
            if (Full(Groups.Count, "groups")) return;
            g = new IgmpGroup { Group = group, First = now, Version = ver };
            Groups[group] = g;
        }
        g.Version = ver;
        if (action == "join")
        {
            bool isNew = !g.Reporters.ContainsKey(host);
            if (isNew && Full(g.Reporters.Count, "members of one group")) return;
            g.Reporters[host] = now;
            g.LastReport = now;
            if (srcs.Count > 0 && !exclude)
            {
                g.Mode = "SSM";
                foreach (var x in srcs) if (!g.Sources.Contains(x)) g.Sources.Add(x);
            }
            if (isNew && !U.IsLinkLocalGroup(group))
            {
                string kind = (srcs.Count > 0 && !exclude) ? "SSM join (S=" + string.Join(",", srcs) + ")" : "join";
                Event("info", ver + " " + kind + ": " + host + " -> " + group, "igmp");
            }
        }
        else if (action == "leave")
        {
            if (g.LastLeave >= 0 && now - g.LastLeave < 3 && !g.Reporters.ContainsKey(host)) return;   // OS repeats leaves; log once
            g.LastLeave = now;
            g.Leaves++;
            g.Reporters.Remove(host);
            Event("info", ver + " leave: " + host + " left " + group, "igmp");
        }
        else if (action == "block")
            Event("info", ver + " block sources " + string.Join(",", srcs) + " for " + group + " from " + host, "igmp");
    }

    // ------------------------------------------------------------ PIM

    void Pim(byte[] p, string src, string smac, double now)
    {
        if (p.Length < 4) return;
        int ptype = p[0] & 0x0F;
        if (ptype == 0)        // hello
        {
            var r = SeeRouter(src, smac, now, "PIM");
            if (r.Pim == null) r.Pim = new PimInfo();
            var pim = r.Pim;
            pim.Hellos++;
            pim.Last = now;
            int i = 4;
            while (i + 4 <= p.Length)
            {
                int ot = U16(p, i), ol = U16(p, i + 2);
                int v = i + 4;
                if (ot == 1 && ol >= 2 && v + 2 <= p.Length) pim.Holdtime = U16(p, v);
                else if (ot == 19 && ol >= 4 && v + 4 <= p.Length) pim.DrPrio = U.U32(p, v);
                else if (ot == 20 && ol >= 4 && v + 4 <= p.Length)
                {
                    long gid = U.U32(p, v);
                    if (pim.GenId >= 0 && pim.GenId != gid) Event("warn", "PIM neighbor " + src + " changed GenID (router/PIM restarted)", "pim");
                    pim.GenId = gid;
                }
                i += 4 + ol;
            }
            if (pim.Holdtime == 0) Event("warn", "PIM neighbor " + src + " sent holdtime 0 (going down)", "pim");
        }
        else if (ptype == 3)   // join/prune
        {
            SeeRouter(src, smac, now, "PIM");
            try { PimJoinPrune(p, src); } catch { }
        }
        else if (ptype == 5)
        {
            SeeRouter(src, smac, now, "PIM");
            Event("info", "PIM Assert from " + src + " - two routers forwarding the same stream onto this LAN, electing one forwarder", "pim");
        }
    }

    static string PimAddr(byte[] p, int i, int len, int fam) { return fam == 1 ? U.Ip4(p, i) : U.Ip6(p, i); }

    void PimJoinPrune(byte[] p, string src)
    {
        int i = 4;
        int fam = p[i];
        int alen = fam == 1 ? 4 : 16;
        string upstream = PimAddr(p, i + 2, alen, fam);
        i += 2 + alen;
        int ngroups = p[i + 1];
        i += 4;
        for (int gi = 0; gi < ngroups; gi++)
        {
            fam = p[i]; alen = fam == 1 ? 4 : 16;
            string grp = PimAddr(p, i + 4, alen, fam);
            i += 4 + alen;
            int nj = U16(p, i), npr = U16(p, i + 2);
            i += 4;
            for (int pass = 0; pass < 2; pass++)
            {
                string action = pass == 0 ? "Join" : "Prune";
                int cnt = pass == 0 ? nj : npr;
                for (int k = 0; k < cnt; k++)
                {
                    fam = p[i]; alen = fam == 1 ? 4 : 16;
                    int flags = p[i + 2];
                    string s = PimAddr(p, i + 4, alen, fam);
                    i += 4 + alen;
                    string entry = (flags & 0x02) != 0 ? "(*, " + grp + ") toward RP " + s : "(" + s + ", " + grp + ")" + ((flags & 0x01) != 0 ? " RPT-prune" : "");
                    Event("info", "PIM " + action + " from " + src + " to upstream " + upstream + ": " + entry, "pim");
                }
            }
        }
    }

    // ------------------------------------------------------------ OSPF / VRRP / HSRP

    void Ospf(byte[] p, string src, string smac, double now)
    {
        if (p.Length < 24) return;
        int ver = p[0], otype = p[1];
        var r = SeeRouter(src, smac, now, "OSPF");
        if (r.Ospf == null) r.Ospf = new OspfInfo();
        var o = r.Ospf;
        o.Rid = U.Ip4(p, 4); o.Area = U.Ip4(p, 8); o.Ver = ver; o.Last = now;
        if (otype == 1 && p.Length >= 44)
        {
            o.Hello = U16(p, 28);
            o.Prio = p[31];
            o.Dead = U.U32(p, 32);
            o.Dr = U.Ip4(p, 36);
            o.Bdr = U.Ip4(p, 40);
        }
    }

    void Vrrp(byte[] p, string src, string smac, double now)
    {
        if (p.Length < 8) return;
        int ver = p[0] >> 4, vrid = p[1], prio = p[2], cnt = p[3];
        var vips = new List<string>();
        for (int k = 0; k < cnt; k++) if (12 + k * 4 <= p.Length) vips.Add(U.Ip4(p, 8 + k * 4));
        var r = SeeRouter(src, smac, now, "VRRP");
        var old = r.Vrrp;
        r.Vrrp = new VrrpInfo { Ver = ver, Vrid = vrid, Prio = prio, Vips = vips, Last = now, State = "Master" };
        if (old == null) Event("info", "VRRPv" + ver + " master for VRID " + vrid + " is " + src + " (prio " + prio + ") VIP " + string.Join(",", vips), "fhrp");
        foreach (var other in Routers.Values)   // earlier masters for the same VRID are stale now
            if (other.Ip != src && other.Vrrp != null && other.Vrrp.Vrid == vrid && other.Vrrp.State == "Master")
            {
                other.Vrrp.State = "Backup/old master";
                Event("warn", "VRRP VRID " + vrid + " master changed " + other.Ip + " -> " + src, "fhrp");
            }
    }

    void Hsrp(byte[] p, string src, string smac, string dst, double now)
    {
        var st1 = new Dictionary<int, string> { { 0, "Initial" }, { 1, "Learn" }, { 2, "Listen" }, { 4, "Speak" }, { 8, "Standby" }, { 16, "Active" } };
        var st2 = new Dictionary<int, string> { { 1, "Initial" }, { 2, "Learn" }, { 3, "Listen" }, { 4, "Speak" }, { 5, "Standby" }, { 6, "Active" } };
        HsrpInfo info = null;
        string name;
        if (dst == "224.0.0.2" && p.Length >= 20 && p[0] == 0)
            info = new HsrpInfo { Ver = 1, State = st1.TryGetValue(p[2], out name) ? name : p[2].ToString(), Prio = p[5], Group = p[6], Vip = U.Ip4(p, 16) };
        else if (dst == "224.0.0.102" && p.Length >= 30 && p[0] == 1)
            info = new HsrpInfo { Ver = 2, State = st2.TryGetValue(p[4], out name) ? name : p[4].ToString(), Group = U16(p, 6), Prio = U.U32(p, 14), Vip = p[5] == 4 ? U.Ip4(p, 26) : "" };
        if (info == null) return;
        var r = SeeRouter(src, smac, now, "HSRP");
        var old = r.Hsrp;
        info.Last = now;
        r.Hsrp = info;
        if (old == null || old.State != info.State)
            Event(old == null ? "info" : "warn", "HSRPv" + info.Ver + " group " + info.Group + ": " + src + " is " + info.State + " (prio " + info.Prio + ", VIP " + info.Vip + ")", "fhrp");
    }

    // ------------------------------------------------------------ periodic work (once a second)

    public void Tick()
    {
        double now = U.Now();
        lock (Lock)
        {
            double dt = Math.Max(0.001, now - lastTick);
            lastTick = now;
            CurPps = winPkts / dt;
            CurBps = winBytes * 8 / dt;
            winPkts = winBytes = 0;
            Hist.Add(new[] { now, Math.Round(CurPps, 1), Math.Round(CurBps) });
            if (Hist.Count > 180) Hist.RemoveAt(0);
            foreach (var s in Streams.Values)
            {
                s.Pps = s.WinPkts / dt;
                s.Bps = s.WinBytes * 8 / dt;
                s.PeakPps = Math.Max(s.PeakPps, s.Pps);
                s.WinPkts = s.WinBytes = 0;
                bool periodic = s.Category == "control" || s.Category == "discovery" || s.PeakPps < 2;
                if (!s.Stopped && !periodic && now - s.Last > StopSecs && s.Pkts > 20)
                {
                    s.Stopped = true;
                    s.Stops++;
                    Event("err", "Stream STOPPED " + s.Group + ":" + s.Dport + " from " + s.Src + " (silent > " + StopSecs.ToString("0") + "s)", "stream");
                }
            }
            CheckAlarms(now);
        }
    }

    void CheckAlarms(double now)
    {
        var al = new List<Msg>();
        double runningFor = now - Started;
        var v4q = Queriers.Values.Where(q => q.Family == 4).ToList();
        var activeQ = v4q.Where(q => q.Last >= 0 && now - q.Last < Math.Max(260, 2.2 * (q.Interval > 0 ? q.Interval : 125))).ToList();
        if (runningFor > 130 && activeQ.Count == 0)
            al.Add(new Msg("err", "No IGMP querier heard in the last ~2 query intervals. Snooping switches may age out group state or flood/drop multicast. Enable an IGMP querier (or PIM) on this VLAN.") { Key = "no_querier" });
        if (activeQ.Count > 1)
            al.Add(new Msg("info", activeQ.Count + " IGMP queriers active: " + string.Join(", ", activeQ.Select(q => q.Ip)) + " (lowest IP should win; check config if both keep sending)") { Key = "multi_querier" });
        if (activeQ.Any(q => q.Version == 2) && Groups.Values.Any(g => g.Mode == "SSM"))
            al.Add(new Msg("warn", "SSM joins seen but the querier runs IGMPv2 - SSM needs IGMPv3.") { Key = "ssm_v2" });
        var stopped = Streams.Values.Where(s => s.Stopped && now - s.Last < 3600).ToList();
        if (stopped.Count > 0)
            al.Add(new Msg("err", stopped.Count + " stream(s) stopped: " + string.Join(", ", stopped.Take(5).Select(s => s.Group + ":" + s.Dport + " from " + s.Src))) { Key = "stopped" });
        var unj = Streams.Values.Where(s => now - s.Last < 10 && s.Af == 4 && !U.IsLinkLocalGroup(s.Group) && !JoinedHere(s.Group) && s.Src != Local.Ip).ToList();
        if (unj.Count > 0)
        {
            var groups = unj.Select(s => s.Group).Distinct().OrderBy(x => x).ToList();
            al.Add(new Msg("warn", "Receiving " + groups.Count + " group(s) this PC has not joined (" + string.Join(", ", groups.Take(6)) + (groups.Count > 6 ? "..." : "") +
                                   "). Either IGMP snooping is off / unknown multicast is flooded, or this is a SPAN/mirror port.") { Key = "unjoined" });
        }
        if (CurPps > StormPps)
            al.Add(new Msg("err", "Multicast storm? " + CurPps.ToString("#,0") + " pps total (threshold " + StormPps.ToString("#,0") + ")") { Key = "storm" });
        var lossy = Streams.Values.Where(s => (s.Loss > 0 || s.CcErr > 0) && now - s.Last < 30).ToList();
        if (lossy.Count > 0)
            al.Add(new Msg("warn", lossy.Count + " stream(s) with loss/continuity errors: " + string.Join(", ", lossy.Take(5).Select(s => s.Group + ":" + s.Dport))) { Key = "loss" });
        var noDisc = new[] { "SSDP", "mDNS", "LLMNR", "WS-Discovery" };
        var ttl1 = Streams.Values.Where(s => s.TtlMax <= 1 && !U.IsLinkLocalGroup(s.Group) && !noDisc.Contains(s.Kind) && now - s.Last < 30).ToList();
        if (ttl1.Count > 0)
            al.Add(new Msg("info", ttl1.Count + " stream(s) sent with TTL 1 - they can never be routed beyond this subnet: " + string.Join(", ", ttl1.Take(5).Select(s => s.Group + " from " + s.Src))) { Key = "ttl1" });
        var keys = new HashSet<string>(al.Select(a => a.Key));
        foreach (var a in al) if (!alarmKeys.Contains(a.Key)) Event(a.Level, "ALARM: " + a.Text, "alarm");
        foreach (var k in alarmKeys) if (!keys.Contains(k)) Event("ok", "Alarm cleared: " + k, "alarm");
        alarmKeys = keys;
        Alarms = al;
    }

    public bool JoinedHere(string group) { return OsJoins.Contains(group) || ToolJoins.Values.Any(j => j.Group == group); }
    public bool Joined(McStream s) { return JoinedHere(s.Group) || U.IsLinkLocalGroup(s.Group) || s.Src == Local.Ip; }

    // ------------------------------------------------------------ verdict: local L2 or routed?

    public HashSet<string> RouterMacs() { return new HashSet<string>(Routers.Values.Where(r => r.Mac != "").Select(r => r.Mac)); }

    public Verdict GetVerdict(McStream s, HashSet<string> rmacs)
    {
        if (s.Mct != null)
            return new Verdict { Kind = s.Mct.Hops > 0 ? "routed" : "local", Why = s.Mct.Hops + " hop(s) - exact (test packet)", Hops = s.Mct.Hops };
        IPAddress a;
        if (!IPAddress.TryParse(s.Src, out a)) return new Verdict();
        int ver = a.AddressFamily == AddressFamily.InterNetwork ? 4 : 6;
        var nets = Local.Nets.Where(n => n.Version == ver).ToList();
        bool byRouterMac = rmacs.Contains(s.Mac) && !Routers.ContainsKey(s.Src);
        var est = U.HopEstimate(s.TtlLast);
        if (ver == 6 && a.IsIPv6LinkLocal) return new Verdict { Kind = "local", Why = "link-local IPv6 source", Hops = 0 };
        if (nets.Count > 0)
        {
            bool inSub = nets.Any(n => n.Contains(a));
            if (!inSub || byRouterMac)
            {
                var why = new List<string>();
                if (!inSub) why.Add("source not in local subnet");
                if (byRouterMac) why.Add("source MAC is a router");
                return new Verdict
                {
                    Kind = "routed", Hops = est[0] > 0 ? est[0] : -1,
                    Why = string.Join("; ", why) + (est[0] > 0 ? "; ~" + est[0] + " hop(s) if sent with TTL " + est[1] : "; hops >= 1")
                };
            }
            return new Verdict { Kind = "local", Why = "source in local subnet, sender's own MAC", Hops = 0 };
        }
        if (byRouterMac) return new Verdict { Kind = "routed", Why = "source MAC is a router", Hops = est[0] > 0 ? est[0] : -1 };
        return new Verdict { Kind = "unknown", Why = "local subnet unknown (set Local subnet for file replay)" };
    }

    public Querier ElectedQuerier(double now)
    {
        return Queriers.Values.Where(q => q.Family == 4 && q.Last >= 0 && now - q.Last < 260)
                       .OrderBy(q => IpSortKey(q.Ip)).FirstOrDefault();
    }

    public string PimDr(double now)
    {
        var alive = Routers.Values.Where(r => r.Pim != null && now - r.Pim.Last < Math.Max(r.Pim.Holdtime, 30)).ToList();
        if (alive.Count == 0) return "";
        return alive.OrderByDescending(r => r.Pim.DrPrio).ThenByDescending(r => IpSortKey(r.Ip)).First().Ip;
    }

    public static string IpSortKey(string ip)
    {
        IPAddress a;
        if (!IPAddress.TryParse(ip, out a)) return ip;
        var b = a.GetAddressBytes();
        return (b.Length == 4 ? "4" : "6") + BitConverter.ToString(b);
    }

    // ------------------------------------------------------------ diagnose: "why can't I see this group?"

    public List<Msg> Diagnose(string group, string source)
    {
        var o = new List<Msg>();
        IPAddress ga;
        if (!IPAddress.TryParse(group, out ga)) { o.Add(new Msg("err", "'" + group + "' is not a valid IP address.")); return o; }
        bool v4 = ga.AddressFamily == AddressFamily.InterNetwork;
        bool mc = v4 ? (ga.GetAddressBytes()[0] >= 224 && ga.GetAddressBytes()[0] <= 239) : ga.IsIPv6Multicast;
        if (!mc) { o.Add(new Msg("err", group + " is not a multicast address.")); return o; }
        group = ga.ToString();
        double now = U.Now();
        lock (Lock)
        {
            var rmacs = RouterMacs();
            var st = Streams.Values.Where(s => s.Group == group && (string.IsNullOrEmpty(source) || s.Src == source)).ToList();
            bool joined = JoinedHere(group);
            string lbl = LabelFor(group, 0)[0];
            if (lbl != "") o.Add(new Msg("info", group + " is known as: " + lbl));
            if (v4 && Net.Parse("232.0.0.0/8").Contains(ga))
                o.Add(new Msg("info", "This is in the SSM range (232/8): receivers must join with a specific source (IGMPv3), and no RP is used."));
            if (v4 && U.IsLinkLocalGroup(group))
                o.Add(new Msg("info", "Link-local group (224.0.0.x): always flooded in the VLAN, never routed."));
            if (st.Count > 0)
            {
                foreach (var s in st)
                {
                    var v = GetVerdict(s, rmacs);
                    string vend = Known.Vendor(s.Mac);
                    o.Add(new Msg(s.Stopped ? "err" : "ok", "Seen from " + s.Src + " (" + (vend != "" ? vend : s.Mac) + ") to port " + s.Dport + ": " + U.R1(s.Pps) + " pps, " +
                                  (s.Bps / 1e6).ToString("0.00") + " Mbit/s, TTL " + s.TtlLast + ", verdict " + v.Kind.ToUpperInvariant() + " (" + v.Why + ")" + (s.Stopped ? " - currently STOPPED" : "")));
                    if (s.Loss > 0 || s.CcErr > 0)
                        o.Add(new Msg("warn", "Quality: " + s.Loss + " lost, " + s.CcErr + " TS CC errors, jitter " + (s.Jitter * 1000).ToString("0.00") + " ms, max gap " + (s.MaxGap * 1000).ToString("0.0") + " ms"));
                    if (v.Kind == "routed")
                        o.Add(new Msg("info", "Arrives via a router: PIM is delivering it. On the router: show ip mroute " + group + " " + s.Src + "  /  show ip rpf " + s.Src));
                }
            }
            else o.Add(new Msg("warn", "No packets for this group seen on this card."));
            o.Add(new Msg(joined ? "ok" : "info", joined ? "This PC is joined to the group." :
                "This PC has NOT joined the group. With IGMP snooping the switch only sends it to joined ports - use Join to pull it."));
            var qs = Queriers.Values.Where(x => x.Family == (v4 ? 4 : 6) && x.Last >= 0 && now - x.Last < 260).ToList();
            if (qs.Count > 0)
            {
                var el = ElectedQuerier(now);
                var e = (el != null && qs.Contains(el)) ? el : qs[0];
                o.Add(new Msg("ok", "IGMP querier present: " + e.Ip + " (" + (e.Family == 6 ? "MLDv" : "IGMPv") + e.Version + ", interval ~" + (e.Interval > 0 ? U.R1(e.Interval) : "?") + " s)"));
                if (!string.IsNullOrEmpty(source) && e.Version < 3)
                    o.Add(new Msg("warn", "You asked about a specific source (SSM) but the querier is not IGMPv3."));
            }
            else o.Add(new Msg("warn", "No IGMP querier heard on this segment (or not yet - queries come every ~60-125 s). Without a querier snooping can break."));
            IgmpGroup g;
            if (Groups.TryGetValue(group, out g))
                o.Add(new Msg("info", "IGMP reports seen for this group from: " + (g.Reporters.Count > 0 ? string.Join(", ", g.Reporters.Keys.OrderBy(x => x)) : "nobody now") +
                                      " (mode " + g.Mode + (g.Sources.Count > 0 ? ", S=" + string.Join(",", g.Sources) : "") + ")"));
            else
                o.Add(new Msg("info", "No IGMP reports from other hosts seen - normal with snooping (reports only go to router ports). Use a SPAN port to see them."));
            var pim = Routers.Values.Where(r => r.Pim != null).ToList();
            if (pim.Count > 0)
                o.Add(new Msg("ok", "PIM routers on this LAN: " + string.Join(", ", pim.Select(r => r.Ip)) + "; DR = " + PimDr(now) + ". Off-subnet sources can be routed here."));
            else
                o.Add(new Msg("info", "No PIM hellos seen on this LAN - if the source is on another subnet, check PIM is enabled on this VLAN's router interface."));
            if (st.Count == 0 && joined && qs.Count > 0)
                o.Add(new Msg("warn", "Joined + querier OK but no traffic: the source is probably on another subnet and PIM isn't delivering it. Check on routers: PIM on all interfaces " +
                                      "along the path, RP reachable and consistent, RPF (show ip rpf <source>), source TTL > hops, and any multicast boundary/ACL."));
        }
        return o;
    }

    // ------------------------------------------------------------ joins

    public string Join(string group, string source)
    {
        IPAddress ga = IPAddress.Parse(group.Trim());
        IPAddress sa = string.IsNullOrWhiteSpace(source) ? null : IPAddress.Parse(source.Trim());
        bool v4 = ga.AddressFamily == AddressFamily.InterNetwork;
        if (v4 ? !(ga.GetAddressBytes()[0] >= 224 && ga.GetAddressBytes()[0] <= 239) : !ga.IsIPv6Multicast)
            throw new FormatException(ga + " is not a multicast address");
        string key = ga + "|" + (sa != null ? sa.ToString() : "");
        lock (Lock) if (ToolJoins.ContainsKey(key)) return "Already joined";
        Socket s;
        string ifip = Local.Ip;
        if (!v4)
        {
            if (sa != null) throw new NotSupportedException("SSM joins are supported for IPv4 groups only");
            s = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
            s.Bind(new IPEndPoint(IPAddress.IPv6Any, 0));
            s.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.AddMembership, new IPv6MulticastOption(ga, Math.Max(0, Local.Index6)));
        }
        else
        {
            s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            s.Bind(new IPEndPoint(IPAddress.Any, 0));
            IPAddress ifa = string.IsNullOrEmpty(ifip) ? IPAddress.Any : IPAddress.Parse(ifip);
            try
            {
                if (sa != null)
                {
                    var mreq = new byte[12];   // Windows ip_mreq_source: group, source, interface
                    Buffer.BlockCopy(ga.GetAddressBytes(), 0, mreq, 0, 4);
                    Buffer.BlockCopy(sa.GetAddressBytes(), 0, mreq, 4, 4);
                    Buffer.BlockCopy(ifa.GetAddressBytes(), 0, mreq, 8, 4);
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddSourceMembership, mreq);
                }
                else s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(ga, ifa));
            }
            catch { s.Close(); throw; }
        }
        lock (Lock)
        {
            ToolJoins[key] = new JoinEntry { Group = ga.ToString(), Source = sa != null ? sa.ToString() : "", Sock = s };
            OsJoins.Add(ga.ToString());
            Event("ok", "Joined " + ga + (sa != null ? " source " + sa + " (SSM)" : "") + " on " + (string.IsNullOrEmpty(ifip) ? "default interface" : ifip), "join");
        }
        return "Joined " + ga;
    }

    public string Leave(string group, string source)
    {
        string key = group + "|" + (source ?? "");
        JoinEntry j;
        lock (Lock)
        {
            if (!ToolJoins.TryGetValue(key, out j)) return "Not joined";
            ToolJoins.Remove(key);
        }
        try { j.Sock.Close(); } catch { }   // closing the socket drops the membership, Windows sends a Leave
        Event("info", "Left " + group + (string.IsNullOrEmpty(source) ? "" : " source " + source), "join");
        return "Left " + group;
    }

    public void LeaveAll()
    {
        List<JoinEntry> all;
        lock (Lock) { all = ToolJoins.Values.ToList(); ToolJoins.Clear(); }
        foreach (var j in all) try { j.Sock.Close(); } catch { }
    }

    // Groups Windows itself is joined to (netsh), read every few seconds in the background.
    public static HashSet<string> ReadOsJoins()
    {
        var groups = new HashSet<string>();
        foreach (var fam in new[] { "ipv4", "ipv6" })
        {
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), "interface " + fam + " show joins")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                using (var p = Process.Start(psi))
                {
                    string txt = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    foreach (Match m in Regex.Matches(txt, @"\b(2(?:2[4-9]|3\d)\.\d+\.\d+\.\d+)\b")) groups.Add(m.Groups[1].Value);
                    foreach (Match m in Regex.Matches(txt, @"\b(ff[0-9a-f]{2}:[0-9a-f:]+)\b", RegexOptions.IgnoreCase))
                    {
                        IPAddress a;
                        if (IPAddress.TryParse(m.Groups[1].Value, out a)) groups.Add(a.ToString());
                    }
                }
            }
            catch { }
        }
        return groups;
    }

    // ------------------------------------------------------------ exports

    public byte[] PcapBytes()
    {
        List<Frame> frames;
        lock (Lock) frames = Ring.ToList();
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write(0xA1B2C3D4u); w.Write((ushort)2); w.Write((ushort)4); w.Write(0); w.Write(0u); w.Write(65535u);
            w.Write((uint)(frames.Count > 0 ? frames[0].LinkType : 1));
            foreach (var f in frames)
            {
                uint sec = (uint)Math.Floor(f.T);
                uint usec = (uint)((f.T - sec) * 1e6);
                w.Write(sec); w.Write(usec); w.Write((uint)f.Data.Length); w.Write((uint)f.Data.Length);
                w.Write(f.Data);
            }
            w.Flush();
            return ms.ToArray();
        }
    }

    public int FrameCount { get { lock (Lock) return Ring.Count; } }

    static string Csv(object v)
    {
        string s = Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "";
        return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    public string StreamsCsv()
    {
        var sb = new StringBuilder();
        sb.AppendLine("verdict,group,dport,label,src,mac,vendor,vlan,ttl,hops,kind,pps,bps,pkts,bytes,loss,reorder,dup,cc_err,jitter_ms,max_gap_ms,stopped,joined,why");
        lock (Lock)
        {
            var rmacs = RouterMacs();
            foreach (var s in Streams.Values)
            {
                var v = GetVerdict(s, rmacs);
                var vals = new object[]
                {
                    v.Kind, s.Group, s.Dport, s.Label, s.Src, s.Mac, Known.Vendor(s.Mac), s.Vlan >= 0 ? s.Vlan.ToString() : "", s.TtlLast,
                    v.Hops >= 0 ? v.Hops.ToString() : "", s.Kind, Math.Round(s.Pps, 1), Math.Round(s.Bps), s.Pkts, s.Bytes, s.Loss, s.Reorder, s.Dup, s.CcErr,
                    Math.Round(s.Jitter * 1000, 2), Math.Round(s.MaxGap * 1000, 1), s.Stopped, Joined(s), v.Why
                };
                sb.AppendLine(string.Join(",", vals.Select(Csv)));
            }
        }
        return sb.ToString();
    }
}

// ============================================================ test sender

class Sender
{
    readonly Engine e;
    public readonly string Group, IfIp;
    public readonly int Port, Size, Ttl, Dscp;
    public readonly double Pps;
    public long Sent;
    public volatile bool Running = true;
    public string Error = "";
    public readonly double StartedAt = U.Now();

    public Sender(Engine engine, string group, int port, double pps, int size, int ttl, int dscp, string ifip)
    {
        e = engine; Group = group; Port = port; Pps = pps; Size = size; Ttl = ttl; Dscp = dscp; IfIp = ifip;
        var t = new Thread(Run) { IsBackground = true, Name = "sender" };
        t.Start();
    }

    void Run()
    {
        try
        {
            using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, Ttl);
                s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastLoopback, true);
                try { s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.TypeOfService, Dscp << 2); } catch { }
                byte[] sip = new byte[4];
                if (!string.IsNullOrEmpty(IfIp))
                {
                    sip = IPAddress.Parse(IfIp).GetAddressBytes();
                    s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, sip);
                }
                var ep = new IPEndPoint(IPAddress.Parse(Group), Port);
                var pkt = new byte[Math.Max(Engine.MctSize, Size)];
                Encoding.ASCII.GetBytes("MCT1").CopyTo(pkt, 0);
                pkt[4] = (byte)Ttl;
                sip.CopyTo(pkt, 17);
                double interval = 1.0 / Math.Max(0.1, Pps);
                var sw = Stopwatch.StartNew();
                double next = 0;
                uint seq = 0;
                while (Running)
                {
                    Put32(pkt, 5, seq);
                    ulong ns = (ulong)(DateTime.UtcNow - U.Epoch).Ticks * 100UL;
                    Put32(pkt, 9, (uint)(ns >> 32)); Put32(pkt, 13, (uint)ns);
                    s.SendTo(pkt, ep);
                    seq++;
                    Interlocked.Increment(ref Sent);
                    next += interval;
                    double d = next - sw.Elapsed.TotalSeconds;
                    if (d > 0.002) Thread.Sleep((int)(d * 1000));
                    else if (d > 0) Thread.Sleep(0);
                    else if (d < -1) next = sw.Elapsed.TotalSeconds;
                }
            }
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            Running = false;
            e.Event("err", "Sender error: " + ex.Message, "sender");
        }
    }

    static void Put32(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }
    public void Stop() { Running = false; }
}

// ============================================================ capture (Npcap) and file replay

static class Npcap
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool SetDllDirectory(string path);
    [DllImport("wpcap.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    public static extern IntPtr pcap_open_live(string device, int snaplen, int promisc, int to_ms, StringBuilder errbuf);
    [DllImport("wpcap.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    public static extern int pcap_compile(IntPtr p, IntPtr fp, string str, int optimize, uint netmask);
    [DllImport("wpcap.dll", CallingConvention = CallingConvention.Cdecl)] public static extern int pcap_setfilter(IntPtr p, IntPtr fp);
    [DllImport("wpcap.dll", CallingConvention = CallingConvention.Cdecl)] public static extern void pcap_freecode(IntPtr fp);
    [DllImport("wpcap.dll", CallingConvention = CallingConvention.Cdecl)] public static extern int pcap_next_ex(IntPtr p, out IntPtr header, out IntPtr data);
    [DllImport("wpcap.dll", CallingConvention = CallingConvention.Cdecl)] public static extern int pcap_datalink(IntPtr p);
    [DllImport("wpcap.dll", CallingConvention = CallingConvention.Cdecl)] public static extern void pcap_close(IntPtr p);
    [DllImport("wpcap.dll", CallingConvention = CallingConvention.Cdecl)] public static extern IntPtr pcap_geterr(IntPtr p);

    static bool loaded;
    public static bool Installed()
    {
        string dir = Path.Combine(Environment.SystemDirectory, "Npcap");
        if (!File.Exists(Path.Combine(dir, "wpcap.dll"))) return false;
        if (!loaded) { SetDllDirectory(dir); loaded = true; }
        return true;
    }
    public static string Err(IntPtr p) { return Marshal.PtrToStringAnsi(pcap_geterr(p)); }
}

class Capture
{
    readonly Engine e;
    volatile int gen;

    public Capture(Engine engine) { e = engine; }

    // Opens the card right away so errors can be shown at once; packets are read on a background thread.
    public string Start(string device, string ifaceName, LocalInfo local, string bpf)
    {
        Stop();
        if (!Npcap.Installed()) return "NPCAP";
        var err = new StringBuilder(512);
        IntPtr h = Npcap.pcap_open_live(device, 65535, 1, 200, err);
        if (h == IntPtr.Zero)
        {
            err.Clear();
            h = Npcap.pcap_open_live(device, 65535, 0, 200, err);   // some Wi-Fi drivers refuse promiscuous mode
            if (h == IntPtr.Zero) return "Cannot open " + ifaceName + ": " + err;
        }
        string note = "";
        if (!string.IsNullOrWhiteSpace(bpf))
        {
            IntPtr prog = Marshal.AllocHGlobal(16);
            try
            {
                if (Npcap.pcap_compile(h, prog, bpf, 1, 0xFFFFFFFF) != 0) note = "Filter not valid (" + Npcap.Err(h) + "); capturing unfiltered";
                else
                {
                    if (Npcap.pcap_setfilter(h, prog) != 0) note = "Filter failed (" + Npcap.Err(h) + "); capturing unfiltered";
                    Npcap.pcap_freecode(prog);
                }
            }
            finally { Marshal.FreeHGlobal(prog); }
        }
        int ll = Npcap.pcap_datalink(h);
        e.Reset();
        lock (e.Lock)
        {
            e.Local = local;
            e.Cap = new CaptureState { Running = true, Iface = ifaceName, Filter = bpf ?? "", Mode = "live", Started = U.Now() };
        }
        e.Event("ok", "Capture started on " + ifaceName + " (" + (local.Ip != "" ? local.Ip : "?") + ") filter '" + bpf + "'", "capture");
        if (note != "") e.Event("warn", note, "capture");
        int my = ++gen;
        var t = new Thread(() => Loop(h, ll, my)) { IsBackground = true, Name = "capture" };
        t.Start();
        return null;
    }

    void Loop(IntPtr h, int ll, int my)
    {
        try
        {
            while (gen == my)
            {
                IntPtr hdr, data;
                int r = Npcap.pcap_next_ex(h, out hdr, out data);
                if (r == 1)
                {
                    int caplen = Marshal.ReadInt32(hdr, 8);   // pcap_pkthdr: tv_sec(4) tv_usec(4) caplen(4) len(4)
                    if (caplen <= 0 || caplen > 262144) continue;
                    var buf = new byte[caplen];
                    Marshal.Copy(data, buf, 0, caplen);
                    // Npcap's own arrival time is exact; reading happens in batches, so U.Now() would blur jitter.
                    double ts = (uint)Marshal.ReadInt32(hdr, 0) + (uint)Marshal.ReadInt32(hdr, 4) / 1e6;
                    double now = U.Now();
                    e.HandleFrame(buf, Math.Abs(ts - now) < 5 ? ts : now, ll);
                }
                else if (r < 0)
                {
                    if (gen == my)
                    {
                        string msg = Npcap.Err(h);
                        lock (e.Lock) { e.Cap.Running = false; e.Cap.Error = msg; }
                        e.Event("err", "Capture stopped: " + msg, "capture");
                    }
                    break;
                }
            }
        }
        finally { Npcap.pcap_close(h); }
    }

    public void Stop()
    {
        bool was;
        lock (e.Lock) { was = e.Cap.Running; e.Cap.Running = false; }
        gen++;
        if (was) e.Event("info", "Capture stopped", "capture");
    }

    public void Replay(string path, double speed, string subnet)
    {
        Stop();
        var local = new LocalInfo { Iface = "file: " + Path.GetFileName(path) };
        if (!string.IsNullOrWhiteSpace(subnet)) foreach (var part in subnet.Split(',', ';', ' ')) if (part.Trim() != "") local.Nets.Add(Net.Parse(part));
        e.Reset();
        lock (e.Lock)
        {
            e.Local = local;
            e.Cap = new CaptureState { Running = true, Iface = local.Iface, Mode = "replay", Started = U.Now() };
        }
        e.Event("ok", "Replaying " + path + " at " + speed + "x", "capture");
        int my = ++gen;
        var t = new Thread(() =>
        {
            try
            {
                double t0 = -1;
                var sw = Stopwatch.StartNew();
                foreach (var f in PcapFile.Read(path))
                {
                    if (gen != my) return;
                    if (t0 < 0) t0 = f.T;
                    if (speed > 0)
                    {
                        double wait = (f.T - t0) / speed - sw.Elapsed.TotalSeconds;
                        if (wait > 0) Thread.Sleep((int)Math.Min(wait * 1000, 5000));
                    }
                    e.HandleFrame(f.Data, U.Now(), f.LinkType);
                }
                if (gen == my) e.Event("ok", "Replay finished", "capture");
            }
            catch (Exception ex) { e.Event("err", "Replay failed: " + ex.Message, "capture"); }
            finally { if (gen == my) lock (e.Lock) e.Cap.Running = false; }
        }) { IsBackground = true, Name = "replay" };
        t.Start();
    }
}

static class PcapFile
{
    // Reads classic .pcap (micro/nanosecond, either byte order) and .pcapng files.
    public static IEnumerable<Frame> Read(string path)
    {
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (var r = new BinaryReader(fs))
        {
            if (fs.Length < 24) throw new InvalidDataException("not a pcap or pcapng file");
            uint magic = r.ReadUInt32();
            if (magic == 0x0A0D0D0A) { foreach (var f in ReadNg(r)) yield return f; yield break; }
            bool swap, nano;
            if (magic == 0xA1B2C3D4) { swap = false; nano = false; }
            else if (magic == 0xD4C3B2A1) { swap = true; nano = false; }
            else if (magic == 0xA1B23C4D) { swap = false; nano = true; }
            else if (magic == 0x4D3CB2A1) { swap = true; nano = true; }
            else throw new InvalidDataException("not a pcap or pcapng file");
            r.ReadBytes(16);
            uint ll = Fix(r.ReadUInt32(), swap);
            while (fs.Position + 16 <= fs.Length)
            {
                uint sec = Fix(r.ReadUInt32(), swap), frac = Fix(r.ReadUInt32(), swap), incl = Fix(r.ReadUInt32(), swap);
                r.ReadUInt32();
                if (incl > 262144 || fs.Position + incl > fs.Length) yield break;
                var data = r.ReadBytes((int)incl);
                yield return new Frame { T = sec + frac / (nano ? 1e9 : 1e6), Data = data, LinkType = (int)(ll & 0xFFFF) };
            }
        }
    }

    static uint Fix(uint v, bool swap)
    {
        return swap ? (v >> 24) | ((v >> 8) & 0xFF00) | ((v << 8) & 0xFF0000) | (v << 24) : v;
    }

    static IEnumerable<Frame> ReadNg(BinaryReader r)
    {
        var fs = r.BaseStream;
        fs.Position = 0;
        bool swap = false;
        var links = new List<int>();
        var resol = new List<double>();
        while (fs.Position + 12 <= fs.Length)
        {
            long start = fs.Position;
            uint type = r.ReadUInt32();
            uint lenRaw = r.ReadUInt32();
            if (type == 0x0A0D0D0A)
            {
                uint bom = r.ReadUInt32();
                swap = bom == 0x4D3C2B1A;
                links.Clear(); resol.Clear();
            }
            uint len = Fix(lenRaw, swap);
            type = Fix(type, swap);
            if (len < 12 || start + len > fs.Length) yield break;
            fs.Position = start + 8;
            var body = r.ReadBytes((int)len - 12);
            fs.Position = start + len;
            if (type == 1 && body.Length >= 8)          // interface description
            {
                links.Add(Get16(body, 0, swap));
                double res = 1e-6;
                int o = 8;
                while (o + 4 <= body.Length)
                {
                    int code = Get16(body, o, swap), olen = Get16(body, o + 2, swap);
                    if (code == 0) break;
                    if (code == 9 && olen >= 1 && o + 4 < body.Length)
                    {
                        int v = body[o + 4];
                        res = (v & 0x80) != 0 ? Math.Pow(2, -(v & 0x7F)) : Math.Pow(10, -v);
                    }
                    o += 4 + ((olen + 3) & ~3);
                }
                resol.Add(res);
            }
            else if (type == 6 && body.Length >= 20)    // enhanced packet
            {
                uint card = Get32(body, 0, swap);
                int ifid = card < links.Count ? (int)card : int.MaxValue;
                ulong ts = ((ulong)Get32(body, 4, swap) << 32) | Get32(body, 8, swap);
                int cap = (int)Get32(body, 12, swap);
                if (cap < 0 || cap > body.Length - 20) continue;
                var data = new byte[cap];
                Buffer.BlockCopy(body, 20, data, 0, cap);
                double res = ifid < resol.Count ? resol[ifid] : 1e-6;
                yield return new Frame { T = ts * res, Data = data, LinkType = ifid < links.Count ? links[ifid] : 1 };
            }
            else if (type == 3 && body.Length >= 4)     // simple packet
            {
                var data = new byte[body.Length - 4];
                Buffer.BlockCopy(body, 4, data, 0, data.Length);
                yield return new Frame { T = U.Now(), Data = data, LinkType = links.Count > 0 ? links[0] : 1 };
            }
        }
    }

    static int Get16(byte[] b, int o, bool swap) { return swap ? (b[o] << 8) | b[o + 1] : b[o] | (b[o + 1] << 8); }
    static uint Get32(byte[] b, int o, bool swap)
    {
        return swap ? ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3]
                    : b[o] | ((uint)b[o + 1] << 8) | ((uint)b[o + 2] << 16) | ((uint)b[o + 3] << 24);
    }
}
