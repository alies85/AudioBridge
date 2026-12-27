using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace AudioBridge;

internal enum TextKey
{
    Title, Description, InterfaceLanguage, Source, System, App, Refresh, DefaultOutput, ChooseApp,
    SystemDetails, AppDetails, AppUnsupported, Microphone, Meter, Start, Stop, DriverDownload,
    DriverMissing, Idle, Connecting, Live, Stopping, Stopped, ReadFailed, AudioFailed, StartTimedOut,
    ParkFailed, InvalidPlayback, SourceClosed, SourceUnavailable, CableUnavailable, CableCleanupFailed,
    LanguageSaveFailed, DriverTitle, DriverInstall, DriverDownloading, DriverSetupOpen, DriverRestart, DriverInstallFailed
}

internal static class UiText
{
    internal static string Get(TextKey key, bool english)
    {
        var (fa, en) = key switch
        {
            TextKey.Title => ("پل صدا", "AudioBridge"),
            TextKey.Description => ("صدای ویندوز را به میکروفون مجازی بفرست.", "Send Windows audio to a virtual microphone."),
            TextKey.InterfaceLanguage => ("زبان برنامه", "App language"),
            TextKey.Source => ("منبع صدا", "Audio source"),
            TextKey.System => ("خروجی ویندوز", "Windows output"),
            TextKey.App => ("یک برنامه", "One app"),
            TextKey.Refresh => ("تازه‌سازی", "Refresh"),
            TextKey.DefaultOutput => ("خروجی پیش‌فرض ویندوز", "Default Windows output"),
            TextKey.ChooseApp => ("برنامه را انتخاب کن", "Select an app"),
            TextKey.SystemDetails => ("همهٔ صداهایی که از این خروجی پخش می‌شوند.", "All sound playing through this output."),
            TextKey.AppDetails => ("برنامه را باز کن و در صورت نیاز فهرست را تازه کن.", "Open the app and refresh the list if needed."),
            TextKey.AppUnsupported => ("انتخاب برنامه به نسخهٔ جدیدتر ویندوز نیاز دارد.", "Capturing individual apps requires a newer version of Windows."),
            TextKey.Microphone => ("میکروفون در برنامهٔ مقصد", "Microphone in the receiving app"),
            TextKey.Meter => ("شدت صدای ارسالی", "Outgoing audio level"),
            TextKey.Start => ("شروع انتقال", "Start routing"),
            TextKey.Stop => ("توقف انتقال", "Stop routing"),
            TextKey.DriverDownload => ("سایت رسمی", "Official website"),
            TextKey.DriverTitle => ("نصب VB-CABLE لازم است", "VB-CABLE is required"),
            TextKey.DriverInstall => ("نصب VB-CABLE", "Install VB-CABLE"),
            TextKey.DriverMissing => ("نصب‌کنندهٔ رسمی رو باز کن، نصب رو تأیید کن و ویندوز رو دوباره راه‌اندازی کن.", "Open the official setup, approve the installation, then restart Windows."),
            TextKey.DriverDownloading => ("در حال دریافت نصب‌کنندهٔ رسمی…", "Downloading the official installer…"),
            TextKey.DriverSetupOpen => ("در پنجرهٔ VB-Audio روی Install Driver بزن.", "Select Install Driver in the VB-Audio setup window."),
            TextKey.DriverRestart => ("بعد از نصب، ویندوز رو دوباره راه‌اندازی کن.", "Restart Windows after installation."),
            TextKey.DriverInstallFailed => ("نصب‌کننده باز نشد. دوباره تلاش کن یا از سایت رسمی بگیر.", "Couldn’t open setup. Try again or download it from the official website."),
            TextKey.Idle => ("کابل پس از شروع انتقال فعال می‌شود.", "The cable turns on when routing starts."),
            TextKey.Connecting => ("در حال برقراری اتصال…", "Connecting…"),
            TextKey.Live => ("در حال ارسال صدا به میکروفون مجازی", "Sending audio to the virtual microphone"),
            TextKey.Stopping => ("در حال توقف…", "Stopping…"),
            TextKey.Stopped => ("انتقال متوقف شد و کابل غیرفعال است.", "Routing stopped and the cable is off."),
            TextKey.ReadFailed => ("دستگاه‌های صدا خوانده نشدند.", "Couldn’t read the audio devices."),
            TextKey.AudioFailed => ("اتصال صوتی قطع شد یا برقرار نشد.", "Couldn’t start or keep the audio connection."),
            TextKey.StartTimedOut => ("اتصال به صدای برنامه زمان‌بر شد. دوباره تلاش کن.", "Connecting to the app’s audio timed out. Try again."),
            TextKey.ParkFailed => ("غیرفعال‌کردن کابل تأیید نشد. دوباره تازه‌سازی کن.", "Couldn’t confirm the cable was disabled. Refresh and try again."),
            TextKey.InvalidPlayback => ("برای منبع، بلندگو یا هدفون را انتخاب کن.", "Select a speaker or headphones as the source."),
            TextKey.SourceClosed => ("برنامهٔ انتخابی بسته شد. آن را دوباره باز و انتخاب کن.", "The selected app closed. Reopen it and select it again."),
            TextKey.SourceUnavailable => ("برنامهٔ انتخابی در دسترس نیست. فهرست را تازه کن.", "The selected app is unavailable. Refresh the list."),
            TextKey.CableUnavailable => ("کابل مجازی فعال نشد. دوباره تلاش کن.", "Couldn’t enable the virtual cable. Try again."),
            TextKey.CableCleanupFailed => ("غیرفعال‌کردن کابل تأیید نشد. پل صدا را دوباره باز کن.", "Couldn’t confirm the cable was disabled. Reopen AudioBridge."),
            TextKey.LanguageSaveFailed => ("زبان برای اجرای بعدی ذخیره نشد.", "The language preference couldn’t be saved."),
            _ => throw new ArgumentOutOfRangeException(nameof(key))
        };
        return english ? en : fa;
    }

    private const string Settings = @"HKEY_CURRENT_USER\Software\AudioBridge";
    private const string Language = "Language";

    internal static bool LoadEnglish()
    {
        try { return Registry.GetValue(Settings, Language, null) as string != "fa"; }
        catch (UnauthorizedAccessException) { return true; }
        catch (SecurityException) { return true; }
        catch (IOException) { return true; }
    }

    internal static bool SaveLanguage(bool english)
    {
        try
        {
            Registry.SetValue(Settings, Language, english ? "en" : "fa", RegistryValueKind.String);
            return true;
        }
        catch (UnauthorizedAccessException) { return false; }
        catch (SecurityException) { return false; }
        catch (IOException) { return false; }
    }
}
