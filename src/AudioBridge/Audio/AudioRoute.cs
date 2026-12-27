using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace AudioBridge
{
    internal sealed class AudioRoute
    {
        private readonly string sourceId;
        private readonly string destinationId;
        private readonly int processId;
        private readonly DateTime processStart;
        private readonly string executable;
        private int level;

        internal AudioRoute(string sourceId, string destinationId, int processId,
            DateTime processStart, string executable)
        {
            this.sourceId = sourceId;
            this.destinationId = destinationId;
            this.processId = processId;
            this.processStart = processStart;
            this.executable = executable;
        }

        internal int ReadLevel() => Interlocked.Exchange(ref level, 0);

        internal void Run(CancellationToken token, Action ready)
        {
            IAudioClient input = null;
            IAudioClient output = null;
            IAudioCapture capture = null;
            IAudioRender render = null;
            IntPtr format = IntPtr.Zero;
            bool inputStarted = false;
            bool outputStarted = false;

            using (var captureReady = new AutoResetEvent(false))
            using (var renderReady = new AutoResetEvent(false))
            using (Process target = processId == 0 ? null : OpenTarget())
            {
                string playbackId = target == null ? sourceId ?? CoreAudio.DefaultPlayback()?.Id : null;
                if (target == null && (playbackId == null || StringComparer.OrdinalIgnoreCase.Equals(playbackId, destinationId)))
                    throw new RouteException(RouteFailure.InvalidPlayback, "برای منبع، بلندگو یا هدفون را انتخاب کن.");

                using (CableSession session = CableSession.Start(executable, token))
                try
                {
                    if (target == null)
                    {
                        input = CoreAudio.OpenEndpoint(playbackId);
                        CoreAudio.Check(input.GetMixFormat(out format));
                    }
                    else
                    {
                        input = CoreAudio.OpenProcess(processId, token);
                        format = WaveFormat.StereoPcm();
                    }

                    var wave = new WaveFormat(format);
                    uint flags = CoreAudio.Loopback | CoreAudio.EventCallback;
                    if (target != null) flags |= CoreAudio.ConvertFormat;
                    CoreAudio.Check(input.Initialize(0, flags, 0, 0, format, IntPtr.Zero));
                    CoreAudio.Check(input.SetEventHandle(captureReady.SafeWaitHandle.DangerousGetHandle()));
                    capture = CoreAudio.Service<IAudioCapture>(input);

                    output = CoreAudio.OpenEndpoint(destinationId);
                    CoreAudio.Check(output.Initialize(0, CoreAudio.EventCallback | CoreAudio.ConvertFormat,
                        600000, 0, format, IntPtr.Zero));
                    CoreAudio.Check(output.SetEventHandle(renderReady.SafeWaitHandle.DangerousGetHandle()));
                    CoreAudio.Check(output.GetBufferSize(out uint outputFrames));
                    CoreAudio.Check(output.GetDevicePeriod(out long period, out _));
                    render = CoreAudio.Service<IAudioRender>(output);

                    int frameBytes = wave.FrameBytes;
                    int queueFrames = Math.Max(1, wave.Rate / 10);
                    var queue = new SampleQueue(queueFrames * frameBytes);
                    var packet = new byte[queueFrames * frameBytes];
                    var playback = new byte[checked((int)outputFrames * frameBytes)];
                    uint ahead = Math.Min(outputFrames, (uint)Math.Max(wave.Rate * 25 / 1000,
                        wave.Rate * period * 2 / 10000000));
                    var events = new WaitHandle[] { token.WaitHandle, captureReady, renderReady };

                    token.ThrowIfCancellationRequested();
                    CoreAudio.Check(input.Start());
                    inputStarted = true;
                    FillOutput(output, render, queue, playback, ahead, frameBytes);
                    CoreAudio.Check(output.Start());
                    outputStarted = true;
                    ready();

                    var watchdog = Stopwatch.StartNew();
                    while (WaitHandle.WaitAny(events, 50) != 0)
                    {
                        int packetLevel = ReadInput(capture, queue, packet, wave);
                        if (packetLevel > Volatile.Read(ref level))
                            Interlocked.Exchange(ref level, packetLevel);
                        FillOutput(output, render, queue, playback, ahead, frameBytes);
                        if (target != null && watchdog.ElapsedMilliseconds >= 500)
                        {
                            if (target.HasExited)
                                throw new RouteException(RouteFailure.SourceClosed, "برنامهٔ انتخابی بسته شد. آن را دوباره باز و انتخاب کن.");
                            watchdog.Restart();
                        }
                    }
                }
                finally
                {
                    if (outputStarted)
                    {
                        output.Stop();
                        output.Reset();
                    }
                    if (inputStarted) input.Stop();
                    CoreAudio.Release(render);
                    CoreAudio.Release(capture);
                    CoreAudio.Release(output);
                    CoreAudio.Release(input);
                    Marshal.FreeCoTaskMem(format);
                    Interlocked.Exchange(ref level, 0);
                }
            }
        }

        private Process OpenTarget()
        {
            Process target = null;
            try
            {
                target = Process.GetProcessById(processId);
                if (!target.HasExited && target.StartTime == processStart) return target;
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            target?.Dispose();
            throw new RouteException(RouteFailure.SourceUnavailable, "برنامهٔ انتخابی در دسترس نیست. فهرست را تازه کن.");
        }

        private static int ReadInput(IAudioCapture capture, SampleQueue queue, byte[] packet, WaveFormat wave)
        {
            int peak = 0;
            for (int read = 0; read < 32; read++)
            {
                CoreAudio.Check(capture.GetNextPacketSize(out uint available));
                if (available == 0) break;
                CoreAudio.Check(capture.GetBuffer(out IntPtr data, out uint frames, out uint flags, out _, out _));
                try
                {
                    if (frames == 0) break;
                    int bytes = checked((int)frames * wave.FrameBytes);
                    int retained = Math.Min(packet.Length, bytes);
                    if ((flags & CoreAudio.Silent) != 0)
                    {
                        Array.Clear(packet, 0, retained);
                    }
                    else
                    {
                        Marshal.Copy(IntPtr.Add(data, bytes - retained), packet, 0, retained);
                        peak = Math.Max(peak, wave.Peak(packet, retained));
                    }
                    queue.Write(packet, retained);
                }
                finally { CoreAudio.Check(capture.ReleaseBuffer(frames)); }
            }
            return peak;
        }

        private static void FillOutput(IAudioClient client, IAudioRender render, SampleQueue queue,
            byte[] playback, uint ahead, int frameBytes)
        {
            CoreAudio.Check(client.GetCurrentPadding(out uint padding));
            if (padding >= ahead) return;
            uint frames = ahead - padding;
            int bytes = checked((int)frames * frameBytes);
            int copied = queue.Read(playback, bytes);
            CoreAudio.Check(render.GetBuffer(frames, out IntPtr destination));
            try
            {
                if (copied == 0) return;
                Array.Clear(playback, copied, bytes - copied);
                Marshal.Copy(playback, 0, destination, bytes);
            }
            finally { CoreAudio.Check(render.ReleaseBuffer(frames, copied == 0 ? CoreAudio.Silent : 0)); }
        }
    }

    internal enum RouteFailure
    {
        InvalidPlayback, SourceClosed, SourceUnavailable, CableUnavailable, CableCleanupFailed
    }

    internal sealed class RouteException : Exception
    {
        internal RouteFailure Failure { get; }
        internal RouteException(RouteFailure failure, string message) : base(message) { Failure = failure; }
    }

    internal sealed class SampleQueue
    {
        private readonly byte[] bytes;
        private int head;
        private int count;

        internal SampleQueue(int capacity) { bytes = new byte[capacity]; }

        internal void Write(byte[] source, int length)
        {
            int remove = Math.Max(0, count + length - bytes.Length);
            head = (head + remove) % bytes.Length;
            count -= remove;
            int tail = (head + count) % bytes.Length;
            int first = Math.Min(length, bytes.Length - tail);
            Buffer.BlockCopy(source, 0, bytes, tail, first);
            Buffer.BlockCopy(source, first, bytes, 0, length - first);
            count += length;
        }

        internal int Read(byte[] destination, int capacity)
        {
            int length = Math.Min(capacity, count);
            int first = Math.Min(length, bytes.Length - head);
            Buffer.BlockCopy(bytes, head, destination, 0, first);
            Buffer.BlockCopy(bytes, 0, destination, first, length - first);
            head = (head + length) % bytes.Length;
            count -= length;
            return length;
        }
    }

    internal sealed class WaveFormat
    {
        internal readonly int Rate;
        internal readonly int FrameBytes;
        private readonly int bits;
        private readonly int channels;
        private readonly int encoding;

        internal WaveFormat(IntPtr data)
        {
            encoding = (ushort)Marshal.ReadInt16(data, 0);
            channels = (ushort)Marshal.ReadInt16(data, 2);
            Rate = Marshal.ReadInt32(data, 4);
            FrameBytes = (ushort)Marshal.ReadInt16(data, 12);
            bits = (ushort)Marshal.ReadInt16(data, 14);
            if (encoding == 0xfffe) encoding = Marshal.ReadInt32(data, 24);
            if (FrameBytes == 0 || Rate <= 0 || channels == 0) throw new InvalidOperationException();
        }

        internal static IntPtr StereoPcm()
        {
            IntPtr data = Marshal.AllocCoTaskMem(18);
            Marshal.WriteInt16(data, 0, 1);
            Marshal.WriteInt16(data, 2, 2);
            Marshal.WriteInt32(data, 4, 44100);
            Marshal.WriteInt32(data, 8, 44100 * 4);
            Marshal.WriteInt16(data, 12, 4);
            Marshal.WriteInt16(data, 14, 16);
            Marshal.WriteInt16(data, 16, 0);
            return data;
        }

        internal int Peak(byte[] samples, int length)
        {
            double peak = 0;
            int stride = bits / 8;
            if (stride == 0 || channels * stride > FrameBytes) return 0;
            for (int frame = 0; frame + FrameBytes <= length; frame += FrameBytes * 4)
            {
                for (int channel = 0; channel < channels; channel++)
                {
                    int offset = frame + channel * stride;
                    double value;
                    if (encoding == 3 && bits == 32)
                        value = BitConverter.ToSingle(samples, offset);
                    else if (encoding == 1 && bits == 16)
                        value = BitConverter.ToInt16(samples, offset) / 32768.0;
                    else if (encoding == 1 && bits == 24)
                        value = (samples[offset] << 8 | samples[offset + 1] << 16 | samples[offset + 2] << 24) / 2147483648.0;
                    else if (encoding == 1 && bits == 32)
                        value = BitConverter.ToInt32(samples, offset) / 2147483648.0;
                    else
                        continue;
                    if (!double.IsNaN(value)) peak = Math.Max(peak, Math.Abs(value));
                }
            }
            return (int)(Math.Min(1, peak) * 1000);
        }
    }
}
