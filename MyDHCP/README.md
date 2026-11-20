# MyDHCP

A DHCP server for Windows with a modern GUI. Pick one network card, wired, Wi-Fi or a USB adapter plugged in later, and MyDHCP hands out IPv4 addresses on that card only. You can watch every device go through Discover → Offer → Request → Ack.

Useful for lab benches, configuring new devices (cameras, switches, IoT, PLCs) that expect DHCP, or a quick isolated network on a spare adapter.

![Overview](docs/mydhcp-overview.png)

## Features

- **One card only.** The server binds to the chosen card's address and drops packets that arrive on any other interface. Replies are forced out of the same card (`IP_UNICAST_IF`), so other cards and networks are not affected.
- **Any adapter.** Wired, Wi-Fi and USB adapters are listed, including ones plugged in while the app is running. Bluetooth and virtual adapters are hidden.
- **Set the card's own IP.** Give the card a fixed IP, mask and optional gateway that match your pool, or set it back to automatic. This uses `netsh`, and Windows asks for administrator permission.
- **Gateway can be any IP.** The gateway handed to clients doesn't have to be this PC.
- **Pool and options:** pool start/end, subnet mask, gateway, two DNS servers, domain name and lease time. A **Suggest pool** button fills a sensible range (.100–.200 on a /24).
- **Devices** that received an address, with MAC, host name, status and expiry.
- **Address pool view:** every address in the pool, colour-coded as leased, offered, reserved, this PC/gateway or free.
- **DORA stages:** one row per exchange, showing each step as it happens (renewals go straight to Request → Ack).
- **Reservations:** always give a MAC the same IP. You can type one in or reserve a connected device in one click.
- **Safety checks:**
  - **Other DHCP servers.** Before starting, MyDHCP broadcasts a probe and warns you if another DHCP server answers on that network. You can also run the check by hand.
  - **Ping before offer.** Each address is pinged before it is offered; an address that answers is skipped and blocked for 10 minutes.
  - **Auto-stop.** The server stops by itself if its card disconnects or changes address.
- **Leases survive restarts.** They are saved to `MyDHCP.leases`.
- **Log** of everything the server did.

| Pool & options | DORA stages |
|---|---|
| ![Pool](docs/mydhcp-pool.png) | ![DORA](docs/mydhcp-dora.png) |

## Requirements

- Windows 10 or 11. .NET Framework 4.x is built in.
- Administrator permission only for changing the card's own IP address (a UAC prompt appears).
- On first start, Windows Firewall may ask to allow MyDHCP on the network. Allow it, or clients won't get answers.

## Quick start (isolated test network)

1. Connect the device to configure to a spare wired or USB adapter, directly or through a small switch.
2. **Network card:** choose that adapter. Under **This card's own IP address** enter e.g. `192.168.50.1` / `255.255.255.0` and press **Apply fixed IP**.
3. **Pool & options:** press **Suggest pool** (gives `192.168.50.100 – .200`). Set a gateway or DNS if the devices need them.
4. Press **Start server**. MyDHCP first checks for other DHCP servers on that card and stops if it finds one.
5. Watch the device appear under **DORA stages** and **Devices**.
6. When finished, press **Stop server** and, if you like, **Set back to automatic** on the card.

> ⚠️ Don't start MyDHCP on a network that already has a DHCP server, such as your home or office LAN. Two servers handing out addresses causes conflicts. The built-in check warns you, but the decision is yours.

## Pages

| Page | What's there |
|---|---|
| Overview | Server state, serving card, devices with an IP, free addresses, pool usage bar, recent activity |
| Network card | Choose the card; see its current address; set a fixed IP or go back to automatic; check for other DHCP servers |
| Pool & options | Pool range, mask, gateway, DNS, domain, lease time, ping check |
| Devices | Active leases; reserve a device; clear all leases |
| Address pool | Every address and who has it (a preview while stopped) |
| DORA stages | Live Discover / Offer / Request / Ack per exchange, plus NAK, Decline, Release, Inform |
| Reservations | MAC → IP table (edit while the server is stopped) |
| Log | Full server log |

## Protocol support

- Messages: DISCOVER, OFFER, REQUEST (new leases and renewals), ACK, NAK, DECLINE, RELEASE, INFORM.
- Options sent: 1 subnet mask, 3 router, 6 DNS, 15 domain name, 28 broadcast address, 51 lease time, 54 server identifier, 58/59 renewal (T1) and rebinding (T2) times.
- Options read: 12 host name, 50 requested address, 53 message type, 54 server identifier.
- Replies go to the relay agent (giaddr) when present, to the client's address when it has one, and otherwise to broadcast. This means it also works behind a DHCP relay.
- IPv4 only (no DHCPv6).

## Files

Both files are created next to `MyDHCP.exe`.

| File | Contents |
|---|---|
| `MyDHCP.ini` | Chosen card, pool, options, ping-check setting and reservations (`reserve=MAC\|IP\|name`) |
| `MyDHCP.leases` | Active leases (`MAC\|IP\|host\|expiry`), reloaded on start; expired ones are dropped |

## Command line

```
MyDHCP.exe [--dark | --light] [--page overview|card|pool|devices|poolview|dora|reservations|log]
```

`--dark` / `--light` override the Windows theme, and `--page` opens a page directly.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1      # -> ..\bin\MyDHCP.exe
```

This uses `csc.exe` from .NET Framework 4.x (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319`). The code sticks to C# 5 syntax for that compiler.

| Source | |
|---|---|
| `src/MyDHCP.cs` | DHCP engine: packet parsing/building, lease table, allocation, ping check, rogue-server probe, lease file |
| `src/MyDHCP.Gui.cs` | WinForms interface: theme, custom controls, pages, card configuration, settings |

## Troubleshooting

| Problem | Fix |
|---|---|
| Devices never get an address | Allow MyDHCP in Windows Firewall (private networks). Check the card is up and has the fixed IP shown on Network card. |
| "Another DHCP server answered" | You're on a network that already has DHCP. Use a separate adapter / isolated switch. |
| An address is skipped | Something already answers ping on it; MyDHCP blocks it for 10 minutes. Turn off the ping check if you don't want this. |
| Server stopped by itself | The card was unplugged or its IP changed. Reconnect and start again. |
