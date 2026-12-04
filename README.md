![GUI](gui.png)

# dpn-fx3060v-updater

RTL960x NIJIKA Firmware Updater: a desktop tool that installs a firmware image
on the D-Link DPN-FX3060V over SSH, from the stock shell. It is the GUI port of
`tools/ssh-flash.py` of [NijikaWrt](https://github.com/PururinCollective/dpn-fx3060v-openwrt).

The web GUI of stock V2.0.6 and later verifies an RSA-2048 signature of
D-Link's on the uploaded image and rejects any other image. The stock shell
does not run that check. This tool logs in over SSH, has the router fetch the
image over HTTP, runs the same `fwu.sh <bank> <image>` that the web upgrade
runs, sets the trial boot and reboots. The image always goes to the inactive
bank; the running firmware is not overwritten.

Images it installs:

* the NijikaWrt `-factory.bin` (stock D-Link tar: `fwu.sh dtb kimage rootfs
  fwu_ver hw_ver md5.txt`);
* a stock D-Link firmware image, for example the patched V2.0.6 of
  NijikaWrt `tools/patch-stock-sig.sh`.

## Status

The tool is experimental. Tested on a DPN-FX3060V with stock
`DPN-FX3060V_V2.0.6`, from Linux (Mono): SSH enabled, `NijikaWrt_r50_25.12.5`
fetched and verified (md5), written to bank 0 by `fwu.sh`, trial boot set,
reboot into bank 0 (U-Boot log on the serial console).

Keep a serial console (ttyS0, 115200 8N1) attached with a log for every
install. Recovery: NijikaWrt `docs/RECOVERY.md`.

## Requirements

* PC:
  * Windows with .NET Framework 4.8.1, or Linux with Mono (`mono-complete`).
  * The PC on the LAN of the router (for example 192.168.0.2).
  * The PC firewall accepts inbound TCP from the router: the router fetches
    the image from a temporary HTTP server of the tool on a random port.
* Router:
  * The stock D-Link firmware running, with the stock account (`tmadmin`).
  * The other bank is the target. One bank always keeps the stock D-Link
    firmware, at least V1.1.2 (A1) or V2.0.6 (B1) (NijikaWrt `AGENTS.md`
    section 10).

The tool is one executable: the SSH library (SSH.NET) is embedded in it.

## Usage

1. Boot the router into the stock firmware and connect the PC to a LAN port.
2. Start the tool:
   * Windows: `dpn-fx3060v-updater.exe`.
   * Linux: `mono dpn-fx3060v-updater.exe`. The log is also written to the
     terminal (standard error, prefix `[ssh-flash]`).
3. Fill in the fields:

   | Field | Default | Description |
   |---|---|---|
   | Host/IP Address | `192.168.0.1` | LAN address of the router |
   | Port | `22` | SSH port |
   | Username | `tmadmin` | Stock account (SSH and web GUI) |
   | Password | `Adm@` | Leave `Adm@` or empty to derive the default password from the MAC address |
   | Firmware Image | | The `.bin` or `.tar` image to install (*Browse*) |

4. Click *FLASH!*. Confirm the target bank when the tool asks
   ("Write ... to bank N and reboot?").
5. Wait for "done. The router reboots into bank N.". Do not power off the
   router or close the tool while the image is written. Closing the window
   during an update asks for a confirmation: the target bank can be left
   incomplete, the running firmware is not changed.

## Default password

The stock password of `tmadmin` is `Adm@XXXX`, where `XXXX` is the last four
hexadecimal digits of the router's MAC address in upper case. The tool reads
the MAC address from the ARP table of the PC (`SendARP` / `arp -a` on Windows,
`/proc/net/arp`, `ip neigh` or `arp` on Linux) and fills in the password. For a
router at `40:86:cb:76:7e:45` the password is `Adm@7E45`.

When the login fails, the stock password has been changed: the tool reports
this and asks for the password. When the MAC address cannot be read, open
`http://192.168.0.1/` once so the PC learns it, or enter the password.

## Update via SSH

The tool runs these steps and writes each to *Logs*:

1. Compute the md5 of the image.
2. Log in over SSH (password or keyboard-interactive). When SSH does not
   answer, enable it through the stock web GUI (next section).
3. Leave the D-Link CLI for the shell (`sh`).
4. Read the running bank from `/proc/cmdline`: `root=31:8` is bank 0,
   `root=31:11` is bank 1. The target is the other bank. The tool refuses to
   write the running bank.
5. Serve the image from the PC over HTTP; the router fetches it with `curl`
   to `/tmp/img.tar`. The md5 on the router must match the md5 on the PC.
6. Extract `fwu.sh` and `md5.txt` from the image into `/tmp` and run
   `sh fwu.sh <bank> /tmp/img.tar`. `fwu.sh` reads `md5.txt` from its
   working directory; an image without `md5.txt` (the NijikaWrt factory
   image) still runs. The installer checks the image (md5, volume sizes, running bank) and writes
   `dtb`, `kimage` and `rootfs` to the target bank. It must end with
   "Successfully updated image <bank>"; otherwise nothing is committed and the
   running firmware is untouched.
7. Set the trial boot: `nv setenv sw_tryactive <bank>` and
   `nv setenv sw_updater ssh`.
8. Reboot. U-Boot boots the target bank once with its watchdog. After a good
   boot the stock `fw_loaded.sh` commits the new bank; otherwise the router
   returns to the previous bank.

On NijikaWrt, check the result with `nijika boot`: `[ OK ] bank <n>: stock
firmware ...`.

## SSH enable

Secure Shell (SSH) is off on the stock firmware by default. When SSH does not
answer on the Port, the tool turns it on through the stock web GUI. The web
GUI login uses the Username and Password first:

1. Log in to the web GUI: read `/admin/login.asp`, then post
   `/boaform/admin/formLogin` with `username`, `save=Login`, `submit-url` and
   `encodePassword` (the password in base64, as the stock login page sends
   it), with the `postSecurityFlag` checksum. boa authenticates the client IP
   address after a good login. A client IP address that is already logged in
   is accepted as logged in.
2. Read the Remote Access page (`/rmtacc.asp` or `/admin/rmtacc.asp`, HTTP,
   then HTTPS). The checkbox field names are taken from the page the router
   serves, not hardcoded.
3. Post the Remote Access form (`formSAC`) with the *Secure Shell(SSH)* LAN
   boxes ticked for IPv4 and IPv6, as *Apply Changes* does (with the
   `postSecurityFlag` checksum of the stock web GUI). The other settings on
   the page keep their current values. SSH on the WAN is not opened.
4. Wait for the service and retry the SSH login (up to 5 attempts).

When the web GUI rejects the user name or password, the tool asks for the
web GUI password and tries again. The web GUI account can differ from the SSH
account. After three bad web GUI logins the stock firmware locks the login for
about one minute; the tool then stops.

To enable SSH by hand: stock web GUI *Advance -> Remote Access -> Secure
Shell(SSH)*, tick the LAN box for IPv4 and IPv6, *Apply Changes*.

The tool does not turn SSH off after the update. To turn it off on the stock
firmware: *Advance -> Remote Access -> Secure Shell(SSH)*, untick the LAN box
for IPv4 and IPv6, *Apply Changes*.

## Troubleshooting

| Message | Action |
|---|---|
| could not read the router's MAC address from the ARP table | Open `http://<router>/` once, or enter the password. |
| the "tmadmin" login failed: the stock password has been changed | Enter the password when the tool asks. |
| the web GUI login is locked after three bad attempts | Wait one minute, then click *FLASH!* again with the correct web GUI password. |
| could not enable SSH through the web GUI | Enable SSH by hand (section "SSH enable"), then click *FLASH!* again. |
| SSH still does not answer ... after the web GUI enabled it | Check the Port, wait for the router, try again. |
| SSH is answering ... but the handshake failed | The SSH library does not accept the legacy algorithms of the stock dropbear (ssh-rsa host key). Use a build with SSH.NET 2020.0.2. |
| the router could not fetch the image | Allow inbound TCP from the router in the PC firewall; check that the router reaches the PC address in the log. |
| md5 mismatch after copy | Try again; check the cable and the image file. |
| the installer did not finish | Nothing was committed; read the `fwu.sh` output in *Logs*. |

## Build

Visual Studio 2022 (".NET desktop development"), or from the command line:

```
msbuild dpn-fx3060v-updater.sln /restore /p:Configuration=Release
```

Output: `dpn-fx3060v-updater/bin/Release/dpn-fx3060v-updater.exe`. The NuGet
package SSH.NET 2020.0.2 (net40 build) is embedded in the executable at build
time.

## License

GPL-2.0-only ([LICENSE](LICENSE)); each source file carries the SPDX
identifier. The executable embeds SSH.NET (MIT): see
[THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES). Ship both files with the binaries.

Anime4000/Pururin Collective
