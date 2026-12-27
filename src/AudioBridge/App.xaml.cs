using System;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace AudioBridge;

public partial class App : Application
{
    private BridgeWindow window;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1 && (args[0] == "--cable-session" || args[0] == "--park-cable"))
            return CableSession.RunCommand(args[0]);

        using var instance = new Mutex(true, @"Local\AudioBridge.Desktop", out bool firstInstance);
        if (!firstInstance) return 0;
        bool parked = CableSession.RunCommand("--park-cable") == 0;
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Start(ignored =>
        {
            var dispatcher = DispatcherQueue.GetForCurrentThread();
            SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(dispatcher));
            _ = new App(parked);
        });
        return 0;
    }

    private readonly bool parked;

    public App() : this(true) { }

    private App(bool parked)
    {
        this.parked = parked;
        InitializeComponent();
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        window = new BridgeWindow(parked);
        window.Activate();
    }
}
