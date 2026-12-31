# NexDrop

Windows and Android applications for direct file transfer on a shared local network.

## Install and use

- Windows 10/11 x64: run `dist/NexDrop-Setup.exe`. Installation is per user, with Desktop and Start menu shortcuts and a Windows Installed Apps uninstall entry. The runtime is bundled. A portable ZIP is also provided; extract the entire ZIP before launching NexDrop.exe.
- Android 8.0 or later: copy `dist/NexDrop-1.2.0.apk` to your phone, open it and allow installation from that source when prompted. This APK is signed with the project's release key.
- Open NexDrop on both devices and connect them to the same private Wi-Fi. Save a device name on each. Names can be changed later and are independent of the system hostname.
- Select a nearby receiving device, or use Connect by IP with the address shown on the receiver. On Android, use the **Send** tab to send and the **Receive** tab to find your PIN, IP address and device name. Enter the receiver's 4-digit PIN. Update both devices to version 1.2 or later for PIN pairing. The receiver approves each file separately.
- Windows receives into `Downloads/NexDrop` by default. Under Recent activity, choose **Open received files** or **Change save folder**. Android receives into its app-private storage: on **Receive**, choose **Save received files...** to export files with the system file picker. Export files you want to keep before uninstalling Android NexDrop.
- Multiple files can be selected; they are sent sequentially. Windows also supports dropping files after selecting a device. Zip folders before sending them.
- Keep the apps open and Android visible during transfers. Android background/foreground services, folder transfer, resumable uploads, auto updates and internet transfers are not implemented.

## Networking and trust

NexDrop uses UDP port 45872 (IPv4 broadcast and multicast group 239.255.77.77) for discovery and TCP port 45873 for transfers. Allow the application on **Private** networks when Windows Firewall prompts. If necessary allow the bundled executable `NexDrop/.runtime/dotnet.exe` in Windows Firewall. Do not disable the firewall. Some guest networks, VPNs and routers with AP/client isolation block local peer connections; manual IP cannot bypass that isolation.

Discovery names and sender names are self-reported and are not authenticated identities. Each installation has a persistent device ID and a unique TLS certificate. Four-digit PINs are generated locally with a cryptographic random generator, change every 10 minutes, and can be refreshed with **New PIN**. Three failed pairing attempts rotate the PIN and pause pairing for 30 seconds; refreshing cannot bypass that pause. PINs are not broadcast, saved to settings, or sent in plaintext.

NexDrop uses Bouncy Castle's established J-PAKE implementation to authenticate possession of the PIN inside the TLS connection. The authenticated server participant ID contains the full SHA-256 hash of the server certificate; both endpoints check this binding before any file metadata or data is sent. Pairing uses the library's NIST 3072-bit group, SHA-256 and mutual key confirmation. The PIN is a short-lived pairing secret; every incoming file still requires explicit receiver approval. Files remain protected by TLS. No account, cloud relay or external server is required.

Version 1.2 uses protocol 2, which is incompatible with earlier pairing versions. Install the updated EXE/APK on both devices. Device names, IDs, TLS identities, history and completed received files are retained on update. The displayed PIN is temporary and changes on app restart.

Only one incoming and one outgoing transfer can run at a time. Transfers stream in bounded buffers. Android stages selected documents in its cache to obtain a stable file length; this requires free space for a second copy of outgoing files. Duplicate names receive a numeric suffix. Unsafe paths and Windows-reserved names are rejected. Incomplete incoming files are deleted when a connection fails; completed received files are never auto-opened. There is no fixed application file-size cap, but available storage and filesystem limits apply.

## Build from source

Windows prerequisites: .NET 11 SDK and Desktop Runtime, plus MinGW-w64 (`g++` and `windres`). Android prerequisites: JDK 17+, Android SDK platform 36 and build-tools 36.1.0. The pinned Bouncy Castle libraries and license are under `vendor/`. No online package restore or Gradle installation is required for builds. The Android build also uses Python 3 to prepare the library JAR for R8.

```powershell
powershell -ExecutionPolicy Bypass -File scripts/build-windows.ps1
powershell -ExecutionPolicy Bypass -File scripts/build-android.ps1
dotnet run --project tests/NexDrop.Tests.csproj -c Release -p:UseSharedCompilation=false --disable-build-servers
dotnet run --project tests/ui/NexDrop.UiTests.csproj -c Release -p:UseSharedCompilation=false --disable-build-servers
```

The build scripts accept tool paths as parameters. Android builds use the Android SDK's javac/R8/aapt/zipalign/apksigner pipeline directly. Keep `build/signing/nexdrop-release.p12` and `build/signing/keystore-password.txt` backed up **privately**. Android updates must use this same key; losing it prevents updating an existing installation. Never include these files when sharing the app or source code. Windows binaries are unsigned and Windows may show a publisher/SmartScreen warning.

Windows settings, private identity and history live under `%LOCALAPPDATA%/NexDrop`. Uninstalling Windows NexDrop leaves those settings and received files intact. Android uses Android Keystore for its TLS private key and app preferences for its device name and ID. Reinstalling without retaining app data creates a new identity and code.

## Verification

`tests/` exercises the actual Windows engine over local TLS sockets, including binary integrity, duplicate filenames, empty files, Unicode, rejection, incorrect PINs, PIN expiry and pairing attempt limits, safe filenames, persistent identity, cancellation and interrupted-transfer cleanup. See `VALIDATION.md` for the checks performed on this build and remaining hardware testing.
