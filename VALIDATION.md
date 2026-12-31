# Build validation — 31 December 2026

## Version 1.2 four-digit pairing

- Both apps now use temporary four-digit numeric PINs. PINs rotate every 10 minutes and can be manually refreshed. Three unsuccessful pairing attempts rotate the PIN and pause pairing for 30 seconds.
- PIN authentication uses the vendored Bouncy Castle J-PAKE implementation with its standard NIST 3072-bit group and SHA-256. The full TLS certificate hash is bound into the authenticated server participant ID. File metadata is sent only after mutual key confirmation.
- Windows engine tests passed for successful transfers with four-digit pairing, incorrect PIN rejection, expiry, stale PIN rejection, rate-limit policy, refresh restrictions and recovery after a pause. Existing file-integrity, duplicate-name, zero-byte, Unicode, rejection, cancellation and interrupted-upload checks continue to pass.
- Protocol 2 requires version 1.2 or later on both devices. Updates retain the existing device identity and files; PINs themselves are temporary.
- Actual network attempts with three incorrect PINs activated the Windows receiver's pause; a new connection with the correct PIN was refused during that pause.
- Windows-to-Android and Android-to-Windows protocol-2 J-PAKE pairing passed against the signed 1.2 APK in the emulator. Each direction transferred a 2,097,159-byte file and verified every byte.
- Android instrumentation checks passed for exactly four ASCII digits, PIN expiry, stale PIN rejection, attempt limits and recovery. Windows UI checks also passed at all six normal/compact layout sizes, including real Accept/Decline transfers and restoring the minimized window.

## Version 1.1 interface update

- Windows now uses separate device, sharing, transfer and activity cards, with scrollable content and clearer action labels. Android has Send, Receive and Activity tabs, larger touch targets and separate cards for connection codes and saved files.
- The Windows receive prompt reserves a separate footer for Accept file and Decline. File details and long save paths scroll independently. The prompt restores a minimized window when a request arrives.
- UI regression checks passed with 180-character filenames, long sender names and long save paths at 100%, 150% and 200% simulated layout scales, in both normal and compact windows. Both decisions remained visible within every ancestor's bounds. Accept and Decline actions were exercised.
- Actual TLS uploads through the Windows main-window approval callback passed: accepting saved exactly matching bytes, declining refused the upload, and a minimized window was restored in both cases.
- Android versionCode is now 2 (version 1.1.0), signed with the existing project key so it can update version 1.0.0 without uninstalling.
- The signed 1.1.0 APK installed successfully over the previous build in the emulator. Send, Receive and Activity screen contents were checked through the UI hierarchy; Send and Receive screenshots were visually reviewed. The connection code and device identity survived the update. Tab changes reset the content scroll position.

## Completed checks

- Windows Release compilation: zero errors and zero warnings.
- Signed Android release APK: Android SDK apksigner verification passed for v2 and v3 signatures; installed successfully in the API 36.1 Android emulator.
- Real Windows engine tests passed for a 4 MB binary with exact content comparison, duplicate names, zero-byte files, Unicode names and text, receiver rejection, incorrect TLS verification code, path/reserved-name validation, persistent device name/ID/certificate, outgoing cancellation and removal of interrupted uploads.
- Android Java engine sent a 2,097,159-byte binary to the Windows C# engine over TLS; Windows verified every byte.
- Windows C# engine sent a 2,097,159-byte binary to the Android Java engine over TLS; Android verified every byte and confirmed the saved file to Windows.
- Android interoperability tests ran against the installed signed release APK using a separate instrumentation APK signed with the same project key. The test APK is under build/android-tests and is not distributed.
- The Windows portable package includes its own isolated .NET runtime, so recipients do not need the .NET SDK or a separate runtime installation.
- The packaged Windows app reached a responsive NexDrop main window and listened on TCP 45873 using only its bundled runtime. Main-window controls were inspected through Windows UI Automation.
- The Android main activity launched successfully; its UI hierarchy showed the device name, connection code, IP addresses, file actions and Ready status.
- Windows displayed the Android emulator's announcement in its nearby-device list. Full discovery in both directions on physical Wi-Fi remains to be checked.

## Practical limits and remaining checks

The emulator uses NAT and forwarded ports. Physical-device testing on your actual Wi-Fi is still needed to confirm discovery, firewall prompts and router compatibility. Windows-to-Windows and Android-to-Android use the same tested sender/receiver engines, but two physical devices of each platform have not been available for testing here.

Android must remain visible during transfers. Interrupted transfers restart from the beginning. Folders must be zipped. Android receives into private app storage and provides a system-picker export action. Windows installer files are unsigned; Windows may display an unknown-publisher warning.

Before broadly distributing, test installation, device naming, discovery, manual-IP connections, accepting/declining transfers and exporting received files on your own Windows laptop and Android phone. Keep the Android signing key private and backed up.
