// Tests for the parts of both tools that read data from the network or from files.
// Windows:  powershell -ExecutionPolicy Bypass -File .\tests\run.ps1
// Linux:    sh tests/run.sh   (needs mono-mcs)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;

static class Tests
{
    static int failed, passed;
    static void Check(string what, bool ok) { if (ok) passed++; else { failed++; Console.WriteLine("FAIL  " + what); } }

    static int Main()
    {
#if DHCP
        Dhcp();
#else
        Multicast();
#endif
        Console.WriteLine(passed + " passed, " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }

#if DHCP
    const BindingFlags Priv = BindingFlags.Instance | BindingFlags.NonPublic;
    static List<string> stages = new List<string>();

    static DhcpServer NewServer(string leaseFile)
    {
        var s = new ServerSettings
        {
            ServerIp = IPAddress.Parse("192.168.50.1"), Mask = IPAddress.Parse("255.255.255.0"),
            PoolStart = IpUtil.ToU(IPAddress.Parse("192.168.50.100")), PoolEnd = IpUtil.ToU(IPAddress.Parse("192.168.50.110")),
            LeaseSeconds = 3600, PingCheck = false, LeaseFile = leaseFile
        };
        var srv = new DhcpServer();
        typeof(DhcpServer).GetField("s", Priv).SetValue(srv, s);
        typeof(DhcpServer).GetField("udp", Priv).SetValue(srv, new UdpClient(AddressFamily.InterNetwork));
        srv.Stage += (mac, xid, host, stage, ip) => stages.Add(stage);
        return srv;
    }

    static byte[] Packet(byte type, byte mac, string ciaddr, string requested, string serverId, string host)
    {
        var p = new List<byte>(new byte[240]);
        p[0] = 1; p[1] = 1; p[2] = 6; p[7] = 9; p[33] = mac;
        if (ciaddr != null) { var c = IPAddress.Parse(ciaddr).GetAddressBytes(); for (int i = 0; i < 4; i++) p[12 + i] = c[i]; }
        p[236] = 99; p[237] = 130; p[238] = 83; p[239] = 99;
        p.AddRange(new byte[] { 53, 1, type });
        if (requested != null) { p.Add(50); p.Add(4); p.AddRange(IPAddress.Parse(requested).GetAddressBytes()); }
        if (serverId != null) { p.Add(54); p.Add(4); p.AddRange(IPAddress.Parse(serverId).GetAddressBytes()); }
        if (host != null) { var h = Encoding.ASCII.GetBytes(host); p.Add(12); p.Add((byte)h.Length); p.AddRange(h); }
        p.Add(255);
        return p.ToArray();
    }

    static string Send(DhcpServer srv, byte[] pkt)
    {
        stages.Clear();
        typeof(DhcpServer).GetMethod("Handle", Priv).Invoke(srv, new object[] { pkt });
        return string.Join(" ", stages);
    }

    static void Dhcp()
    {
        const string me = "192.168.50.1";
        string file = Path.GetTempFileName();

        var srv = NewServer(file);
        Check("discover gets an offer", Send(srv, Packet(1, 1, null, null, null, "pc")) == "DISCOVER OFFER");
        Check("request gets an ack", Send(srv, Packet(3, 1, null, "192.168.50.100", me, "pc")) == "REQUEST ACK");
        Check("renewal gets an ack", Send(srv, Packet(3, 1, "192.168.50.100", null, null, "pc")) == "RENEW ACK");

        var before = srv.Snapshot().Single();
        Send(srv, Packet(1, 1, null, null, null, "pc"));
        var after = srv.Snapshot().Single();
        Check("a new discover does not cancel a running lease", !after.OfferOnly && after.Expires == before.Expires);

        Check("devices of another server on this network are left alone", !Send(srv, Packet(3, 7, null, "192.168.50.20", null, "other")).Contains("NAK"));
        Check("renewals of another server's devices are left alone", !Send(srv, Packet(3, 7, "192.168.50.20", null, null, "other")).Contains("NAK"));
        Check("a device from another network is told to start over", Send(srv, Packet(3, 8, null, "10.0.0.5", null, "moved")).EndsWith("NAK"));
        Check("a taken address is refused", Send(srv, Packet(3, 9, null, "192.168.50.100", me, "x")).EndsWith("NAK"));

        for (int i = 0; i < 50; i++) Send(srv, Packet(4, 20, null, "192.168.50." + (100 + i), me, null));
        Check("a device can only decline its own address", srv.Snapshot().Count(l => l.Declined) == 0);
        Send(srv, Packet(1, 2, null, null, null, null));
        Send(srv, Packet(3, 2, null, "192.168.50.101", me, null));
        Send(srv, Packet(4, 2, null, "192.168.50.101", me, null));
        Check("declining its own address blocks it", srv.Snapshot().Count(l => l.Declined) == 1);

        // Without cleaning, the lease line would be cut in two and lost at the next start.
        Send(srv, Packet(1, 3, null, null, null, "a\r\nAA-AA-AA-AA-AA-AA|192.168.50.105|x|3155378975999999999"));
        Send(srv, Packet(3, 3, null, "192.168.50.102", me, "a\r\nAA-AA-AA-AA-AA-AA|192.168.50.105|x|3155378975999999999"));
        Check("a line break in a host name does not damage the lease file", File.ReadAllLines(file).All(l => l.Split('|').Length == 4));

        long ok = DateTime.UtcNow.AddHours(1).Ticks;
        File.WriteAllText(file, "00-00-00-00-00-01|192.168.50.103|a|-5\n00-00-00-00-00-02|192.168.50.104|b|" + ok + "\n");
        var again = NewServer(file);
        typeof(DhcpServer).GetMethod("LoadLeases", Priv).Invoke(again, null);
        Check("one damaged line does not lose the other leases", again.Snapshot().Count == 1);

        var target = typeof(DhcpServer).GetMethod("ReplyTo", BindingFlags.Static | BindingFlags.NonPublic);
        Check("a refusal is broadcast", target != null && target.Invoke(null, new object[] { Packet(3, 1, "192.168.50.9", null, null, null), true }).ToString() == "255.255.255.255:68");
        Check("a renewal is answered directly", target != null && target.Invoke(null, new object[] { Packet(3, 1, "192.168.50.9", null, null, null), false }).ToString() == "192.168.50.9:68");

        var rnd = new Random(1);
        bool threw = false;
        for (int n = 0; n < 100000 && !threw; n++)
        {
            var p = Packet((byte)rnd.Next(0, 10), (byte)rnd.Next(4), "192.168.50." + rnd.Next(256), "192.168.50." + rnd.Next(256), null, "h");
            for (int k = rnd.Next(12); k > 0; k--) p[rnd.Next(p.Length)] = (byte)rnd.Next(256);
            Array.Resize(ref p, rnd.Next(p.Length + 1));
            // Only parsing is under test here, so replies are not sent.
            if (p.Length > 240) p[24] = 0;
            try { typeof(DhcpServer).GetMethod("Handle", Priv).Invoke(srv, new object[] { p }); }
            catch (Exception ex) { threw = true; Console.WriteLine(ex.InnerException ?? ex); }
        }
        Check("damaged packets never throw", !threw);
        File.Delete(file);
    }
#else
    static byte[] Udp(int src, int group, int port)
    {
        var d = new byte[60];
        d[12] = 8; d[14] = 0x45; d[17] = 46; d[22] = 8; d[23] = 17;
        d[26] = 10; d[27] = (byte)(src >> 16); d[28] = (byte)(src >> 8); d[29] = (byte)src;
        d[30] = 239; d[31] = (byte)(group >> 16); d[32] = (byte)(group >> 8); d[33] = (byte)group;
        d[36] = (byte)(port >> 8); d[37] = (byte)port;
        return d;
    }

    static byte[] Le(params uint[] v) { return v.SelectMany(BitConverter.GetBytes).ToArray(); }

    static int ReadAll(byte[] file)
    {
        string path = Path.GetTempFileName();
        try { File.WriteAllBytes(path, file); return PcapFile.Read(path).Count(); }
        finally { File.Delete(path); }
    }

    static bool Reads(byte[] file)
    {
        try { ReadAll(file); return true; }
        catch (InvalidDataException) { return true; }
        catch (Exception ex) { Console.WriteLine(ex.GetType().Name + ": " + ex.Message); return false; }
    }

    static void Multicast()
    {
        var e = new Engine();
        for (int i = 0; i < 60000; i++) e.HandleFrame(Udp(i, i, 5000), 1000 + i * 1e-4, 1);
        Check("a flood of made-up streams does not fill the memory", e.Streams.Count <= 20000);
        Check("the flood is still counted", e.TotalPkts == 60000);

        e = new Engine();
        for (int i = 0; i < 60000; i++)
        {
            var d = Udp(i, i, 0);
            d[23] = 2; d[34] = 0x16; Array.Copy(d, 30, d, 38, 4);
            e.HandleFrame(d, 1000, 1);
        }
        Check("a flood of made-up joins does not fill the memory", e.Groups.Count <= 20000);

        byte[] demo = File.ReadAllBytes("McastScope/samples/demo.pcap");
        Check("the demo capture reads", ReadAll(demo) > 100);
        Check("an empty file is refused clearly", Reads(new byte[0]));
        Check("a two-byte file is refused clearly", Reads(new byte[2]));
        var head = Le(0x0A0D0D0A, 28, 0x1A2B3C4D, 1, 0xFFFFFFFF, 0xFFFFFFFF, 28, 1, 20, 1, 65535, 20);
        Check("a pcapng packet with a bad card number reads", Reads(head.Concat(Le(6, 36, 0xFFFFFFFF, 0, 0, 4, 4, 0, 36)).ToArray()));
        Check("a pcapng packet with an impossible length reads", Reads(head.Concat(Le(6, 36, 0, 0, 0, 0x7FFFFFF0, 4, 0, 36)).ToArray()));

        var rnd = new Random(1);
        bool ok = true;
        for (int n = 0; n < 2000 && ok; n++)
        {
            var f = (byte[])demo.Clone();
            for (int k = rnd.Next(1, 30); k > 0; k--) f[rnd.Next(n % 2 == 0 ? 200 : f.Length)] = (byte)rnd.Next(256);
            ok = Reads(f);
        }
        Check("damaged capture files never crash", ok);
        e = new Engine();
        for (int n = 0; n < 200000; n++)
        {
            var d = new byte[rnd.Next(0, 200)];
            rnd.NextBytes(d);
            if (d.Length > 34) { d[12] = 8; d[13] = 0; d[14] = 0x45; d[23] = new byte[] { 2, 17, 89, 103, 112 }[n % 5]; d[30] = 224; d[31] = d[32] = 0; }
            e.HandleFrame(d, 1000 + n * 1e-3, 1);
            if (n % 5000 == 0) e.Tick();
        }
        Check("damaged packets are counted, not fatal", e.TotalPkts > 0);
        e.StreamsCsv();
    }
#endif
}
