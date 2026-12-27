<p align="center">
  <img src="packaging/AudioBridge.png" width="84" alt="" />
</p>
<h1 align="center">AudioBridge · پل صدا</h1>
<p align="center">Send sound from one app or your entire Windows output to a virtual microphone.</p>
<p align="center">
  <a href="https://github.com/alies85/AudioBridge/releases/latest"><strong>Download for Windows 11 x64</strong></a> ·
  <a href="https://apps.microsoft.com/detail/9P9PJKLNPDC0">Microsoft Store</a> ·
  <a href="https://github.com/alies85/AudioBridge/releases">All releases</a>
</p>

> The Store link becomes active after Microsoft approves and publishes the app. The portable version is available on GitHub.

<img align="right" width="340" alt="AudioBridge showing Windows output, One app and Start routing" src="packaging/Screenshot.png" />

### Share only what you choose

Play a demo in a meeting without sharing notification sounds. Pick **One app** to send just that app’s audio, or **Windows output** to share everything playing through an output. Keep listening on your speakers or headphones.

### First run

1. Extract the entire release ZIP and open **AudioBridge.exe**. Both .NET and the Windows App SDK are included.
2. If prompted, choose **Install VB-CABLE**. AudioBridge verifies the [official driver download](https://vb-audio.com/Cable/) and opens the installer. Approve the Windows prompt, click **Install Driver** and restart Windows.
3. Choose a source and click **Start routing**.
4. Set the microphone in your meeting or recording app to **CABLE Output**.

<br clear="right" />

**When you stop**, AudioBridge hides the VB-CABLE devices again. This can affect other apps using the same cable. If the microphone is missing, start routing first, then refresh the receiving app’s device list.

**Privacy** · AudioBridge routes audio locally without saving or uploading it. The receiving app controls what happens next. [Privacy policy](packaging/Privacy.md)

### راهنمای فارسی

<div dir="rtl">

فایل زیپ را کامل استخراج کنید و AudioBridge.exe را باز کنید. از منوی بالای برنامه فارسی را انتخاب کنید. اگر درایور VB-CABLE نصب نیست، نصب را از داخل برنامه شروع کنید و بعد از نصب ویندوز را دوباره راه‌اندازی کنید. منبع صدا را انتخاب کنید و انتقال را شروع کنید. در برنامهٔ مقصد، میکروفون را روی CABLE Output بگذارید.

</div>

### Build from source

Use the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows 11 x64. A framework-dependent build needs [Windows App Runtime 2.7](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads).

```powershell
dotnet publish src/AudioBridge/AudioBridge.WinUI.csproj -c Release -o artifacts/portable
./artifacts/portable/AudioBridge.exe
```

[Report an issue](https://github.com/alies85/AudioBridge/issues) · [Store packaging](packaging/Store.md)
