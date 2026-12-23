# Network tools for Windows

Two small, self-contained Windows desktop tools for network troubleshooting and lab work.
Each is a single `.exe` (under 200 KB) with a modern Windows 11–style interface: a sidebar, cards, light/dark mode that follows Windows, and sharp text on high-DPI screens.

| Tool | What it does | |
|---|---|---|
| **[MyDHCP](MyDHCP/)** | A DHCP server with a GUI. Serve addresses on one chosen network card (wired, Wi-Fi or a USB adapter) without affecting the others, and watch every Discover → Offer → Request → Ack exchange live. | <img src="MyDHCP/docs/mydhcp-overview.png" width="320"> |
| **[McastScope](McastScope/)** | A passive multicast investigator. Shows every multicast stream on a card, whether it is local or routed, stream health (RTP / MPEG-TS loss, jitter), IGMP queriers, PIM / OSPF / VRRP / HSRP routers, and raises alarms when something is wrong. | <img src="McastScope/docs/mcastscope-overview.png" width="320"> |

## Download

Ready-to-run executables are attached to the [latest release](../../releases/latest).
Download `MyDHCP.exe` or `McastScope.exe` and run it. No installation is needed.

- Windows 10 or 11 (64-bit). Both use .NET Framework 4.x, which is part of Windows.
- McastScope also needs **[Npcap](https://npcap.com)** for live capture (the default install options are fine).

Windows SmartScreen may warn the first time because the executables are not code-signed. Choose **More info → Run anyway**, or build them yourself from source (below).

## Build from source

No Visual Studio or .NET SDK is needed. The tools are written for the C# compiler that ships with Windows.

```powershell
git clone https://github.com/mohammed-iris/network-tools.git
cd network-tools
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Both executables are written to `.\bin`. Each tool also has its own `build.ps1` in its folder.

## Tests

```powershell
powershell -ExecutionPolicy Bypass -File .\tests\run.ps1
```

They cover what both tools read from the network and from files: DHCP requests, saved leases, multicast packets and capture files, damaged ones included. GitHub runs them on Windows for every pull request.

## Repository layout

```
network-tools/
├── build.ps1              builds both tools into .\bin
├── MyDHCP/
│   ├── README.md          full documentation
│   ├── build.ps1
│   ├── src/               MyDHCP.cs (DHCP engine), MyDHCP.Gui.cs (interface)
│   └── docs/              screenshots
├── tests/                 tests for both tools
└── McastScope/
    ├── README.md          full documentation
    ├── build.ps1
    ├── src/               McastScope.Engine.cs (capture + analysis), McastScope.Ui.cs (interface)
    ├── samples/demo.pcap  demo capture to try it without a network
    └── docs/              screenshots
```

## License

[MIT](LICENSE)
