using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AudioBridge
{
    internal sealed class CableDevices
    {
        private const string Vendor = " (VB-Audio Virtual Cable)";
        private readonly Endpoint[] endpoints;
        internal readonly Endpoint Input;
        internal readonly Endpoint Output;

        private CableDevices(Endpoint[] playback, Endpoint[] recording)
        {
            Input = playback.FirstOrDefault(e => HasName(e, "CABLE Input"));
            Output = recording.FirstOrDefault(e => HasName(e, "CABLE Output"));
            endpoints = playback.Concat(recording).Where(IsCable).ToArray();
        }

        internal static CableDevices Find()
        {
            const uint installed = CoreAudio.Active | CoreAudio.Disabled;
            return new CableDevices(CoreAudio.Endpoints(CoreAudio.Render, installed),
                CoreAudio.Endpoints(CoreAudio.Capture, installed));
        }

        private static bool HasName(Endpoint endpoint, string name)
            => endpoint.Name.Equals(name + Vendor, StringComparison.OrdinalIgnoreCase);

        internal static bool IsCable(Endpoint endpoint)
            => endpoint != null && (HasName(endpoint, "CABLE Input")
                || HasName(endpoint, "CABLE Output") || HasName(endpoint, "CABLE In 16ch"));

        internal void Hide()
        {
            Exception failure = null;
            foreach (Endpoint endpoint in endpoints)
            {
                try { CoreAudio.SetVisibility(endpoint, false); }
                catch (Exception exception) { if (failure == null) failure = exception; }
            }
            if (failure != null) throw failure;
        }

        internal void Enable()
        {
            if (Input == null || Output == null)
                throw new InvalidOperationException("The VB-CABLE endpoints are unavailable.");

            var defaults = new Endpoint[2, 3];
            for (int flow = 0; flow < 2; flow++)
                for (int role = 0; role < 3; role++)
                    defaults[flow, role] = CoreAudio.DefaultEndpoint(flow, role);

            CoreAudio.SetVisibility(Input, true);
            CoreAudio.SetVisibility(Output, true);

            for (int flow = 0; flow < 2; flow++)
            {
                for (int role = 0; role < 3; role++)
                {
                    Endpoint previous = defaults[flow, role];
                    if (previous != null && !IsCable(previous) && IsCable(CoreAudio.DefaultEndpoint(flow, role)))
                        CoreAudio.SetDefaultEndpoint(previous, role);
                }
            }
        }
    }

    // The short-lived helper owns the device states. Closing the pipe, including
    // when the app is terminated, releases the cable and hides the endpoints.
    internal sealed class CableSession : IDisposable
    {
        private const string MutexName = @"Local\AudioBridge.VirtualCable.Session";
        private readonly Process helper;

        private CableSession(Process helper) { this.helper = helper; }

        internal static CableSession Start(string executable, CancellationToken token)
        {
            var helper = Process.Start(new ProcessStartInfo(executable, "--cable-session")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true
            });
            try
            {
                Task<string> response = helper.StandardOutput.ReadLineAsync();
                if (!response.Wait(8500, token) || response.Result != "ready")
                    throw new RouteException(RouteFailure.CableUnavailable, "کابل مجازی فعال نشد. دوباره تلاش کن.");
                return new CableSession(helper);
            }
            catch
            {
                try { CloseHelper(helper); }
                catch (RouteException) { }
                throw;
            }
        }

        public void Dispose() => CloseHelper(helper);

        private static void CloseHelper(Process helper)
        {
            using (helper)
            {
                helper.StandardInput.Close();
                if (!helper.WaitForExit(4500) || helper.ExitCode != 0)
                    throw new RouteException(RouteFailure.CableCleanupFailed, "غیرفعال‌کردن کابل تأیید نشد. پل صدا را دوباره باز کن.");
            }
        }

        internal static int RunCommand(string command)
        {
            try
            {
                WithCableLock(() =>
                {
                    CableDevices devices = CableDevices.Find();
                    if (command == "--park-cable")
                    {
                        devices.Hide();
                        return;
                    }

                    try
                    {
                        devices.Hide();
                        devices.Enable();
                        Console.WriteLine("ready");
                        Console.Out.Flush();
                        Console.ReadLine();
                    }
                    finally { devices.Hide(); }
                });
                return 0;
            }
            catch (Exception exception)
            {
                Console.WriteLine("error " + exception.HResult.ToString("X8"));
                return 1;
            }
        }

        private static void WithCableLock(Action action)
        {
            using (var mutex = new Mutex(false, MutexName))
            {
                try
                {
                    if (!mutex.WaitOne(4000))
                        throw new InvalidOperationException("The cable is already in use.");
                }
                catch (AbandonedMutexException) { }
                try { action(); }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }
}
