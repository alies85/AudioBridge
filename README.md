<img src="packaging/AudioBridge.png" alt="" width="76" />

# AudioBridge · پل صدا

Send Windows audio to a virtual microphone. Pick an output or a single app, then start routing.

- Route sound from a Windows output or one running app.
- Keep listening through your speakers or headphones while you route.
- Switch between English and فارسی. AudioBridge remembers your choice.

### Get started

1. Open AudioBridge on **Windows 11 x64**. If the setup card appears, choose **Install VB-CABLE**. AudioBridge downloads and verifies the official VB-Audio installer, then opens it. Choose **Install Driver** in its window and restart Windows afterward. See the [VB-Audio installation instructions](https://vb-audio.com/Cable/).
2. Pick **Windows output** or **One app**, then select **Start routing**.
3. In the receiving app, choose **CABLE Output** as the microphone. Choose **Stop routing** when you’re done.

### Build from source

Use the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows. The app uses the [Windows App Runtime 2.7](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads) for WinUI.

```powershell
dotnet publish src/AudioBridge/AudioBridge.WinUI.csproj -c Release -o artifacts/portable
./artifacts/portable/AudioBridge.exe
```

Audio stays on the PC. AudioBridge doesn’t record it to disk or send it over the network.
