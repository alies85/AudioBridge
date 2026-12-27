using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AudioBridge
{
    internal sealed class Endpoint
    {
        internal readonly string Id;
        internal readonly string Name;
        internal readonly uint State;

        internal Endpoint(string id, string name, uint state = 1)
        {
            Id = id;
            Name = name;
            State = state;
        }

        public override string ToString() => Name;
    }

    internal static class CoreAudio
    {
        internal const int Render = 0;
        internal const int Capture = 1;
        internal const uint Active = 1;
        internal const uint Disabled = 2;
        internal const uint Loopback = 0x00020000;
        internal const uint EventCallback = 0x00040000;
        internal const uint ConvertFormat = 0x88000000;
        internal const uint Silent = 2;
        internal static bool SupportsAppCapture => Environment.OSVersion.Version.Build >= 20348;

        private static readonly Guid EnumeratorId = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        private static readonly Guid PolicyId = new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
        private static readonly PropertyKey FriendlyName = new PropertyKey(
            new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);

        internal static IDeviceEnumerator Enumerator()
            => (IDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(EnumeratorId));

        internal static Endpoint[] Endpoints(int flow, uint mask = Active)
        {
            IDeviceEnumerator enumerator = Enumerator();
            IDeviceCollection collection = null;
            try
            {
                Check(enumerator.EnumAudioEndpoints(flow, mask, out collection));
                Check(collection.GetCount(out uint count));
                var endpoints = new List<Endpoint>();
                for (uint index = 0; index < count; index++)
                {
                    if (collection.Item(index, out IDevice device) < 0) continue;
                    try { endpoints.Add(Describe(device)); }
                    catch (COMException) { /* Endpoint was removed during enumeration. */ }
                    finally { Release(device); }
                }
                return endpoints.ToArray();
            }
            finally
            {
                Release(collection);
                Release(enumerator);
            }
        }

        internal static Endpoint DefaultPlayback() => DefaultEndpoint(Render, 1);

        internal static Endpoint DefaultEndpoint(int flow, int role)
        {
            IDeviceEnumerator enumerator = Enumerator();
            IDevice device = null;
            try
            {
                int result = enumerator.GetDefaultAudioEndpoint(flow, role, out device);
                if (result == unchecked((int)0x80070490)) return null;
                Check(result);
                return Describe(device);
            }
            finally
            {
                Release(device);
                Release(enumerator);
            }
        }

        private static Endpoint Describe(IDevice device)
        {
            Check(device.GetId(out string id));
            Check(device.GetState(out uint state));
            Check(device.OpenPropertyStore(0, out IPropertyStore store));
            try
            {
                PropertyKey key = FriendlyName;
                Check(store.GetValue(ref key, out PropVariant value));
                try
                {
                    string name = value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) : null;
                    return new Endpoint(id, name ?? id, state);
                }
                finally { PropVariantClear(ref value); }
            }
            finally { Release(store); }
        }

        internal static void SetVisibility(Endpoint endpoint, bool enabled)
        {
            uint desired = enabled ? Active : Disabled;
            IDeviceEnumerator enumerator = Enumerator();
            IDevice device = null;
            IEndpointPolicy policy = null;
            try
            {
                Check(enumerator.GetDevice(endpoint.Id, out device));
                Check(device.GetState(out uint state));
                if (state == desired) return;
                policy = (IEndpointPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(PolicyId));
                Check(policy.SetEndpointVisibility(endpoint.Id, enabled));
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    Check(device.GetState(out state));
                    if (state == desired) return;
                    Thread.Sleep(20);
                }
                throw new TimeoutException("Windows did not change the audio device state.");
            }
            finally
            {
                Release(policy);
                Release(device);
                Release(enumerator);
            }
        }

        internal static void SetDefaultEndpoint(Endpoint endpoint, int role)
        {
            IEndpointPolicy policy = (IEndpointPolicy)Activator.CreateInstance(Type.GetTypeFromCLSID(PolicyId));
            try { Check(policy.SetDefaultEndpoint(endpoint.Id, role)); }
            finally { Release(policy); }
        }

        internal static IAudioClient OpenEndpoint(string id)
        {
            IDeviceEnumerator enumerator = Enumerator();
            IDevice device = null;
            try
            {
                Check(enumerator.GetDevice(id, out device));
                Guid iid = typeof(IAudioClient).GUID;
                Check(device.Activate(ref iid, 23, IntPtr.Zero, out object client));
                return (IAudioClient)client;
            }
            finally
            {
                Release(device);
                Release(enumerator);
            }
        }

        internal static IAudioClient OpenProcess(int processId, CancellationToken token)
        {
            var completion = new ActivationHandler();
            Guid iid = typeof(IAudioClient).GUID;
            IntPtr blob = Marshal.AllocCoTaskMem(12);
            IActivationOperation operation = null;
            try
            {
                Marshal.WriteInt32(blob, 0, 1);          // Process loopback activation
                Marshal.WriteInt32(blob, 4, processId);
                Marshal.WriteInt32(blob, 8, 0);          // Include this process and its children
                var parameters = new PropVariant { Type = 65, BlobSize = 12, BlobPointer = blob };
                Check(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", ref iid, ref parameters,
                    completion, out operation));
                using (token.Register(() => completion.Result.TrySetCanceled()))
                {
                    Task finished = Task.WhenAny(completion.Result.Task, Task.Delay(5000)).GetAwaiter().GetResult();
                    if (finished != completion.Result.Task)
                    {
                        completion.Result.TrySetException(new TimeoutException());
                    }
                    return completion.Result.Task.GetAwaiter().GetResult();
                }
            }
            finally
            {
                Release(operation);
                Marshal.FreeCoTaskMem(blob);
                GC.KeepAlive(completion);
            }
        }

        internal static T Service<T>(IAudioClient client) where T : class
        {
            Guid iid = typeof(T).GUID;
            Check(client.GetService(ref iid, out object service));
            return (T)service;
        }

        internal static void Check(int result)
        {
            if (result < 0) Marshal.ThrowExceptionForHR(result, new IntPtr(-1));
        }

        internal static void Release(object instance)
        {
            if (instance != null && Marshal.IsComObject(instance)) Marshal.ReleaseComObject(instance);
        }

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref PropVariant value);

        [DllImport("mmdevapi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
        private static extern int ActivateAudioInterfaceAsync(string path, ref Guid iid,
            ref PropVariant parameters, IActivationHandler handler, out IActivationOperation operation);
    }

    // Both supported architectures use the 64-bit PROPVARIANT layout.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct PropVariant
    {
        [FieldOffset(0)] internal ushort Type;
        [FieldOffset(8)] internal IntPtr Pointer;
        [FieldOffset(8)] internal int BlobSize;
        [FieldOffset(16)] internal IntPtr BlobPointer;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PropertyKey
    {
        internal Guid FormatId;
        internal uint Id;
        internal PropertyKey(Guid formatId, uint id) { FormatId = formatId; Id = id; }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IDeviceCollection collection);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint context, IntPtr parameters,
            [MarshalAs(UnmanagedType.IUnknown)] out object instance);
        [PreserveSig] int OpenPropertyStore(uint mode, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    // Audio policy interface used by the Windows Sound control panel.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IEndpointPolicy
    {
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id,
            [MarshalAs(UnmanagedType.Bool)] bool visible);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        [PreserveSig] int Initialize(int mode, uint flags, long duration, long periodicity, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int mode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioCapture
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags,
            out ulong position, out ulong counter);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    [ComImport, Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioRender
    {
        [PreserveSig] int GetBuffer(uint frames, out IntPtr data);
        [PreserveSig] int ReleaseBuffer(uint frames, uint flags);
    }

    [ComImport, Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivationOperation
    {
        [PreserveSig] int GetActivateResult(out int result, [MarshalAs(UnmanagedType.IUnknown)] out object instance);
    }

    [ComVisible(true), Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivationHandler
    {
        [PreserveSig] int ActivateCompleted(IActivationOperation operation);
    }

    [ComVisible(true), Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAgileObject { }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class ActivationHandler : IActivationHandler, IAgileObject
    {
        internal readonly TaskCompletionSource<IAudioClient> Result = new TaskCompletionSource<IAudioClient>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public int ActivateCompleted(IActivationOperation operation)
        {
            object instance = null;
            try
            {
                CoreAudio.Check(operation.GetActivateResult(out int result, out instance));
                CoreAudio.Check(result);
                if (Result.TrySetResult((IAudioClient)instance)) instance = null;
            }
            catch (Exception exception) { Result.TrySetException(exception); }
            finally { CoreAudio.Release(instance); }
            return 0;
        }
    }
}
