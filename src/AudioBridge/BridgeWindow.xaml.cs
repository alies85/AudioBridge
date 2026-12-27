using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

namespace AudioBridge;

public sealed partial class BridgeWindow : Window
{
    private readonly DispatcherQueueTimer timer;
    private Endpoint cable;
    private AudioRoute route;
    private CancellationTokenSource cancellation;
    private bool closing;
    private bool routing;
    private bool installingDriver;
    private bool english;
    private TextKey statusKey = TextKey.Idle;
    private bool statusError;
    private string statusDetail;

    internal BridgeWindow(bool initiallyParked)
    {
        InitializeComponent();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "AudioBridge.ico"));
        SizeWindow();
        english = UiText.LoadEnglish();
        LanguageChoice.SelectedIndex = english ? 1 : 0;
        LanguageChoice.SelectionChanged += (_, _) =>
        {
            if (LanguageChoice.SelectedIndex < 0) return;
            english = LanguageChoice.SelectedIndex == 1;
            ApplyLanguage();
            ToolTipService.SetToolTip(LanguageChoice,
                UiText.SaveLanguage(english) ? null : Text(TextKey.LanguageSaveFailed));
        };
        RefreshButton.Click += (_, _) =>
        {
            bool parked = CableSession.RunCommand("--park-cable") == 0;
            RefreshDevices();
            if (!parked) ParkError();
        };
        InstallDriver.Click += async (_, _) => await InstallCableDriver();
        SystemMode.Checked += (_, _) => RefreshDevices();
        AppMode.Checked += (_, _) => RefreshDevices();
        Sources.SelectionChanged += (_, _) => UpdateControls();
        Action.Click += async (_, _) => await ToggleRoute();
        AppWindow.Closing += (_, args) =>
        {
            if (cancellation == null) return;
            args.Cancel = true;
            closing = true;
            StopRoute();
        };

        timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromMilliseconds(60);
        timer.Tick += (_, _) =>
        {
            int peak = routing && route != null ? route.ReadLevel() : 0;
            Meter.Value = Math.Sqrt(peak / 1000.0) * 1000;
        };
        Closed += (_, _) => timer.Stop();
        ApplyLanguage();
        RefreshDevices();
        if (!initiallyParked) ParkError();
        timer.Start();
    }

    private void SizeWindow()
    {
        uint dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        double scale = dpi == 0 ? 1 : dpi / 96.0;
        RectInt32 area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int width = Math.Min((int)(525 * scale), area.Width);
        int height = Math.Min((int)(512 * scale), area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - width) / 2,
            area.Y + (area.Height - height) / 2, width, height));
    }

    private void RefreshDevices()
    {
        if (route != null) return;
        object previous = Sources.SelectedItem;
        try
        {
            CableDevices devices = CableDevices.Find();
            cable = devices.Output == null ? null : devices.Input;
            Sources.Items.Clear();

            if (SystemMode.IsChecked == true)
            {
                string previousDeviceId = (previous as Endpoint)?.Id;
                Sources.Items.Add(new Endpoint(null, Text(TextKey.DefaultOutput)));
                foreach (Endpoint endpoint in CoreAudio.Endpoints(CoreAudio.Render).Where(e => !CableDevices.IsCable(e)))
                {
                    Sources.Items.Add(endpoint);
                    if (endpoint.Id == previousDeviceId) Sources.SelectedItem = endpoint;
                }
            }
            else
            {
                var previousApp = previous as AppSource;
                Sources.Items.Add(Text(TextKey.ChooseApp));
                foreach (AppSource app in AppSource.OpenApps())
                {
                    Sources.Items.Add(app);
                    if (previousApp != null && previousApp.Pid == app.Pid && previousApp.StartedAt == app.StartedAt)
                        Sources.SelectedItem = app;
                }
            }
            if (Sources.SelectedIndex < 0) Sources.SelectedIndex = 0;
            UpdateSourceDetails();
            Microphone.Text = cable == null ? "—" : "CABLE Output";
            DriverSetup.IsOpen = cable == null;
            SetStatus(TextKey.Idle);
            Status.Visibility = cable == null ? Visibility.Collapsed : Visibility.Visible;
        }
        catch (Exception exception)
        {
            cable = null;
            Sources.Items.Clear();
            Microphone.Text = "—";
            DriverSetup.IsOpen = false;
            Status.Visibility = Visibility.Visible;
            SetStatus(TextKey.ReadFailed, true, $" (0x{exception.HResult:X8})");
        }
        finally { UpdateControls(); }
    }

    private async Task InstallCableDriver()
    {
        if (installingDriver || cable != null) return;
        installingDriver = true;
        SetStatus(TextKey.DriverDownloading);
        UpdateControls();
        try
        {
            bool opened = await CableInstaller.RunAsync(() => DispatcherQueue.TryEnqueue(() =>
                SetStatus(TextKey.DriverSetupOpen)));
            RefreshDevices();
            if (opened) SetStatus(TextKey.DriverRestart);
        }
        catch (Exception)
        {
            SetStatus(TextKey.DriverInstallFailed, true);
        }
        finally
        {
            installingDriver = false;
            UpdateControls();
        }
    }

    private async Task ToggleRoute()
    {
        if (route != null)
        {
            StopRoute();
            return;
        }
        if (cable == null || !HasSource()) return;

        var endpoint = Sources.SelectedItem as Endpoint;
        var app = Sources.SelectedItem as AppSource;
        var activeRoute = new AudioRoute(endpoint?.Id, cable.Id, app?.Pid ?? 0,
            app?.StartedAt ?? default, Environment.ProcessPath);
        route = activeRoute;
        cancellation = new CancellationTokenSource();
        CancellationToken token = cancellation.Token;

        void Ready() => DispatcherQueue.TryEnqueue(() =>
        {
            if (route != activeRoute || token.IsCancellationRequested) return;
            routing = true;
            SetStatus(TextKey.Live);
        });

        SetStatus(TextKey.Connecting);
        UpdateControls();
        try
        {
            await Task.Factory.StartNew(() => activeRoute.Run(token, Ready),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            SetStatus(TextKey.Stopped);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            SetStatus(TextKey.Stopped);
        }
        catch (RouteException exception)
        {
            TextKey key = exception.Failure switch
            {
                RouteFailure.InvalidPlayback => TextKey.InvalidPlayback,
                RouteFailure.SourceClosed => TextKey.SourceClosed,
                RouteFailure.SourceUnavailable => TextKey.SourceUnavailable,
                RouteFailure.CableUnavailable => TextKey.CableUnavailable,
                RouteFailure.CableCleanupFailed => TextKey.CableCleanupFailed,
                _ => TextKey.AudioFailed
            };
            SetStatus(key, true);
        }
        catch (TimeoutException) { SetStatus(TextKey.StartTimedOut, true); }
        catch (Exception exception)
        {
            SetStatus(TextKey.AudioFailed, true, $" (0x{exception.HResult:X8})");
        }
        finally
        {
            routing = false;
            route = null;
            cancellation.Dispose();
            cancellation = null;
            Meter.Value = 0;
            UpdateControls();
            if (closing) Close();
        }
    }

    private void StopRoute()
    {
        cancellation.Cancel();
        routing = false;
        SetStatus(TextKey.Stopping);
        UpdateControls();
    }

    private void UpdateControls()
    {
        bool idle = route == null;
        RefreshButton.IsEnabled = idle && !installingDriver;
        SystemMode.IsEnabled = idle && !installingDriver;
        AppMode.IsEnabled = idle && !installingDriver && CoreAudio.SupportsAppCapture;
        Sources.IsEnabled = idle && !installingDriver && Sources.Items.Count > 0;
        InstallDriver.IsEnabled = !installingDriver;
        Action.IsEnabled = idle ? !installingDriver && cable != null && HasSource() : !cancellation.IsCancellationRequested;
        Action.Content = Text(idle ? TextKey.Start : TextKey.Stop);
        string style = idle ? "AccentButtonStyle" : "DefaultButtonStyle";
        if (Application.Current.Resources.TryGetValue(style, out object value) && value is Style buttonStyle)
            Action.Style = buttonStyle;
    }

    private bool HasSource() => Sources.SelectedItem is Endpoint || Sources.SelectedItem is AppSource;

    private void ParkError() => SetStatus(TextKey.ParkFailed, true);

    private string Text(TextKey key) => UiText.Get(key, english);

    private void ApplyLanguage()
    {
        PageContent.FlowDirection = english ? FlowDirection.LeftToRight : FlowDirection.RightToLeft;
        PageContent.Language = english ? "en-US" : "fa-IR";
        Title = Heading.Text = Text(TextKey.Title);
        Description.Text = Text(TextKey.Description);
        SourceLabel.Text = Text(TextKey.Source);
        SystemMode.Content = Text(TextKey.System);
        AppMode.Content = Text(TextKey.App);
        RefreshButton.Content = Text(TextKey.Refresh);
        MicrophoneLabel.Text = Text(TextKey.Microphone);
        DriverSetup.Title = Text(TextKey.DriverTitle);
        InstallDriver.Content = Text(TextKey.DriverInstall);
        DriverLink.Content = Text(TextKey.DriverDownload);
        AutomationProperties.SetName(LanguageChoice, Text(TextKey.InterfaceLanguage));
        AutomationProperties.SetName(Sources, Text(TextKey.Source));
        AutomationProperties.SetName(Meter, Text(TextKey.Meter));

        if (Sources.Items.Count != 0)
        {
            int selected = Sources.SelectedIndex;
            Sources.Items[0] = SystemMode.IsChecked == true
                ? new Endpoint(null, Text(TextKey.DefaultOutput)) : Text(TextKey.ChooseApp);
            Sources.SelectedIndex = selected;
        }
        UpdateSourceDetails();
        UpdateControls();
        RenderStatus();
    }

    private void UpdateSourceDetails()
        => SourceDetails.Text = Text(SystemMode.IsChecked == true
            ? CoreAudio.SupportsAppCapture ? TextKey.SystemDetails : TextKey.AppUnsupported
            : TextKey.AppDetails);

    private void SetStatus(TextKey message, bool error = false, string detail = null)
    {
        statusKey = message;
        statusError = error;
        statusDetail = detail;
        RenderStatus();
    }

    private void RenderStatus()
    {
        string message = Text(statusKey) + statusDetail;
        DriverSetup.Message = DriverSetup.IsOpen && statusKey != TextKey.Idle ? message : Text(TextKey.DriverMissing);
        Status.Text = message;
        string key = statusError ? "SystemFillColorCriticalBrush" : "TextFillColorSecondaryBrush";
        if (Application.Current.Resources.TryGetValue(key, out object value) && value is Brush brush)
            Status.Foreground = brush;
        FrameworkElementAutomationPeer.FromElement(Status)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr window);
}
