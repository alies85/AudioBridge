# Microsoft Store submission

**Listing description**

Requires the VB-Audio VB-CABLE driver. AudioBridge sends audio from a Windows output or one running app to the CABLE Output virtual microphone. Select a source and start routing, then pick CABLE Output as your microphone in the receiving app. AudioBridge is available in English and Persian.

**Notes for certification**

- AudioBridge depends on the separately supplied VB-Audio VB-CABLE driver to expose a virtual microphone. The driver is available at <https://vb-audio.com/Cable/>. The package contains no third-party driver. If the driver is missing, the setup card can download the official VB-Audio ZIP, verify it against a pinned SHA-256 hash, and launch the vendor’s interactive installer. The user approves elevation for the vendor installer and restarts Windows after installation.
- Pick Windows output, start routing, play a test sound, and select CABLE Output in a recording app. For app isolation, choose One app and select the test sound’s source. After Stop, AudioBridge disables the cable endpoints it uses.
- AudioBridge relies on an undocumented Windows audio policy interface to change the availability of VB-CABLE endpoints during a routing session. The app uses documented WASAPI interfaces to capture and render audio. Review this device-management behavior and the third-party driver dependency under sections 10.2.4 and 10.2.8 of the [Microsoft Store policies](https://learn.microsoft.com/windows/apps/publish/store-policies).

**Package**

Run `packaging/Build-StorePackage.ps1` with the package identity name and publisher from Partner Center. The script builds an unsigned x64 MSIX for Store submission using the Windows SDK’s MakeAppx tool. Partner Center requires the assigned identity, listing assets, and certification.
