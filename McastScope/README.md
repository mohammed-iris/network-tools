# McastScope

A passive multicast investigation tool for Windows. Pick a network card and McastScope shows every multicast stream reaching it and how each one gets there (same subnet or routed), plus stream health and who runs the multicast control plane on that segment. It raises alarms when something is wrong.

Built for troubleshooting IPTV / MPEG-TS, RTP video and audio (AES67, Dante), cameras, KNX/IP, PTP and any IGMP / PIM network.

![Overview](docs/mcastscope-overview.png)

## Features

- **Every stream:** group, port, source, vendor (from the MAC address), TTL, estimated hops, type, packets/s, bit/s.
- **Local or routed:** each stream is marked **LOCAL L2** or **ROUTED** with the reason. Possible reasons are a source outside the local subnet, a source MAC belonging to a router, or an exact hop count from a McastScope test packet.
- **Stream health:**
  - RTP sequence loss, reordering and duplicates
  - MPEG-TS continuity-counter errors
  - Interarrival jitter and the largest gap
  - A **stopped** alert when a stream goes silent
- **Control plane:**
  - IGMPv1/v2/v3 and MLDv1/v2 queriers (elected querier, query interval)
  - Membership reports and leaves, including SSM sources
  - PIM hellos (DR election, GenID changes), join/prune and asserts
  - OSPF hellos (router ID, area, DR/BDR)
  - VRRP and HSRP (master/active changes)
- **Alarms:**
  - No IGMP querier, or more than one querier
  - SSM joins with an IGMPv2 querier
  - Stopped streams
  - Unjoined groups arriving (flooding or a SPAN port)
  - Multicast storm
  - Loss or continuity errors
  - Streams sent with TTL 1 that can never be routed
- **Topology map:** routers, then sources → groups → this card, coloured by local/routed, dashed when this PC hasn't joined the group.
- **Join / leave:** pull a group to this port, either ASM or IGMPv3 SSM with a source.
- **Diagnose:** "Why can't I see this group?" checks traffic, the join, the querier and PIM, and tells you what's missing.
- **Test sender:** sends a stream whose packets carry the initial TTL, a sequence number and a timestamp. A second McastScope receiving it shows the **exact** hop count, loss and one-way delay.
- **Replay** `.pcap` / `.pcapng` files at real time, 10×, 100× or full speed.
- **Export** the last 20,000 multicast frames as `.pcap` and the stream list as `.csv`.
- **Custom labels** for your own groups. Built-in labels cover SSDP, mDNS, LLMNR, WS-Discovery/ONVIF, KNX, PTP, NTP, SAP, AES67/Dante, PIM, OSPF, VRRP, HSRP and more.

| Streams | Control plane |
|---|---|
| ![Streams](docs/mcastscope-streams.png) | ![Control plane](docs/mcastscope-control.png) |

![Topology](docs/mcastscope-topology.png)

## Requirements

- Windows 10 or 11, 64-bit. .NET Framework 4.x is built in.
- **[Npcap](https://npcap.com)** for live capture; the default install options are fine. Replaying files works without it.
- Administrator rights are only needed if Npcap was installed with *"Restrict Npcap driver's access to Administrators only"*. McastScope offers to restart elevated if capture is refused.

## Quick start

1. Install Npcap and run `McastScope.exe`.
2. On **Overview**, choose the network card and press **Start capture** in the sidebar.
3. Open **Streams** to see the flows, or **Control plane** to see queriers and routers.

To try it without a multicast network, replay the bundled demo:

```powershell
McastScope.exe --pcap samples\demo.pcap --subnet 10.1.1.0/24
```

You can also use **Replay a file…** on the Overview page. Enter the capture's **Local subnet** so local and routed streams can be told apart.

### Finding out why a group doesn't arrive

1. **Join & diagnose → Join a group**: enter the group (and source for SSM) and press **Join**. Windows sends an IGMP report and the switch should start forwarding.
2. **Why can't I see this group?**: enter the group and press **Check**. The report says whether traffic arrives, whether this PC is joined, whether there is a querier, whether PIM routers are present, and what to check on the routers.

### Testing a path end to end

1. On the receiving PC: run McastScope, start capture, and join the test group (e.g. `239.77.0.1`).
2. On the sending PC: open **Test sender**, set group, port, rate and TTL, then press **Start sending**.
3. The receiver shows the stream as type *McastScope test*, with the exact hop count, loss, reordering and one-way delay. The delay is only meaningful when both clocks are synchronised with NTP.

## How "local or routed" is decided

| Evidence | Verdict |
|---|---|
| McastScope test packet: initial TTL − received TTL | Exact hop count (0 = local) |
| Source is inside the card's subnet and the frame comes from the source's own MAC | LOCAL L2 |
| Source is outside the card's subnet | ROUTED (hops estimated from TTL, assuming a start of 32/64/128/255) |
| Frame's source MAC belongs to a router seen sending PIM/OSPF/VRRP/HSRP | ROUTED |
| IPv6 link-local source | LOCAL L2 |

## Pages

| Page | What's there |
|---|---|
| Overview | Card and filter selection, file replay, tiles (streams, traffic, querier, PIM DR), alarms, 3-minute bandwidth chart |
| Streams | Sortable and filterable stream table and a detail panel with router commands to check |
| Control plane | Queriers, routers and gateways, group membership seen on the wire |
| Topology | Routers, sources → groups → this card |
| Events | Everything noticed, filterable by type and searchable |
| Join & diagnose | Join/leave groups (ASM and SSM), groups Windows is joined to, diagnose a group |
| Test sender | Group, port, rate, payload, TTL, DSCP |
| Labels & export | Custom labels, `.pcap` / `.csv` export, alarm thresholds |

## Test packet format

UDP payload, big-endian, 21-byte header followed by zero padding up to the chosen payload size:

| Offset | Size | Field |
|---|---|---|
| 0 | 4 | Magic `MCT1` |
| 4 | 1 | Initial TTL |
| 5 | 4 | Sequence number |
| 9 | 8 | Send time, nanoseconds since 1970-01-01 UTC |
| 17 | 4 | Sender IPv4 address |

## Files

These files are created next to `McastScope.exe`.

| File | Contents |
|---|---|
| `McastScope.ini` | Last card, capture filter, replay subnet and speed, alarm thresholds, test-sender values |
| `McastScope.labels` | Custom labels, one per line: `network\|port\|name` (empty port = any) |

If Wireshark is installed, its vendor database (`manuf`) is used for MAC vendor names. Otherwise a built-in list of common network and AV vendors is used.

## Command line

```
McastScope.exe [--dark | --light] [--page overview|streams|control|topology|events|join|sender|labels]
               [--iface "<card name>"]                       start capturing on that card
               [--pcap <file> [--speed N] [--subnet CIDR]]   replay a capture (speed 0 = as fast as possible)
```

## Build

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1      # -> ..\bin\McastScope.exe
```

This uses `csc.exe` from .NET Framework 4.x, with C# 5 syntax and an x64 target. Npcap's `wpcap.dll` is loaded at run time from `%WINDIR%\System32\Npcap`, so nothing needs to be installed to build.

| Source | |
|---|---|
| `src/McastScope.Engine.cs` | Npcap capture (P/Invoke), pcap/pcapng reader, Ethernet/VLAN/IPv4/IPv6 parsing, IGMP/MLD/PIM/OSPF/VRRP/HSRP decoding, RTP/MPEG-TS health, alarms, verdicts, diagnose, joins, test sender, exports |
| `src/McastScope.Ui.cs` | WinForms interface: theme, custom controls (tiles, chart, topology map, message lists), pages, settings |

## Limitations

- SSM (source-specific) joins are IPv4 only; IPv6 groups can be joined as ASM.
- The test sender sends IPv4 only.
- On Wi-Fi, many drivers don't support promiscuous mode. You'll see multicast delivered to this PC but not traffic for groups the switch/AP doesn't forward to you.
- With IGMP snooping, other hosts' reports usually go only to router ports. Use a SPAN/mirror port to see everyone's joins.

## History

McastScope started as a Python + scapy tool with a browser dashboard. This version is a native C# rewrite with the same analysis engine, and it needs no Python or browser.
