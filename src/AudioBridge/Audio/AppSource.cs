using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

namespace AudioBridge
{
    internal sealed class AppSource
    {
        internal readonly int Pid;
        internal readonly DateTime StartedAt;
        private readonly string display;

        private AppSource(int pid, DateTime startedAt, string processName, string title)
        {
            Pid = pid;
            StartedAt = startedAt;
            display = processName + "  ·  " + title;
        }

        public override string ToString() => display;

        internal static IEnumerable<AppSource> OpenApps()
        {
            var entries = new List<AppSource>();
            int ownPid;
            using (Process current = Process.GetCurrentProcess()) ownPid = current.Id;
            foreach (Process app in Process.GetProcesses())
            {
                using (app)
                {
                    try
                    {
                        if (app.Id == ownPid || app.MainWindowHandle == IntPtr.Zero
                            || string.IsNullOrWhiteSpace(app.MainWindowTitle)) continue;
                        entries.Add(new AppSource(app.Id, app.StartTime, app.ProcessName, app.MainWindowTitle));
                    }
                    catch (InvalidOperationException) { }
                    catch (Win32Exception) { }
                    catch (NotSupportedException) { }
                }
            }
            return entries.OrderBy(item => item.display, StringComparer.CurrentCultureIgnoreCase);
        }
    }
}
