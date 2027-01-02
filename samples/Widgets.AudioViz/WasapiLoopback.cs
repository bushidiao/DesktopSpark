using System.Runtime.InteropServices;

namespace Widgets.AudioViz;

internal static class WidgetDebug
{
    [System.Diagnostics.Conditional("AUDIOVIZ_DEBUG")]
    public static void Log(string line)
    {
        try
        {
            System.IO.File.AppendAllText(@"C:\Users\u\AppData\Local\Temp\opencode\audioviz_debug.log",
                DateTime.Now.ToString("HH:mm:ss") + " " + line + Environment.NewLine);
        }
        catch (Exception)
        {
        }
    }
}

/// <summary>
/// Zero-dependency WASAPI loopback capture of the default render device mix.
/// Shared-mode loopback pulls whatever the system is playing; the widget computes
/// band energies from the raw PCM without any external library.
/// </summary>
internal sealed class WasapiLoopback : IDisposable
{
    private readonly IAudioClient _client;
    private readonly IAudioCaptureClient _capture;
    private readonly WAVEFORMATEX _format;

    public int Channels => _format.nChannels;
    public int BitsPerSample => _format.wBitsPerSample;
    public ushort FormatTag => _format.wFormatTag; // 1 = PCM int, 3 = IEEE float
    public int BlockAlign => _format.nBlockAlign;

    private WasapiLoopback(IAudioClient client, IAudioCaptureClient capture, WAVEFORMATEX format)
    {
        _client = client;
        _capture = capture;
        _format = format;
    }

    public static WasapiLoopback Start()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        int hr = enumerator.EnumAudioEndpoints(0, 1 /* ACTIVE */, out IMMDeviceCollection devices);
        WidgetDebug.Log($"enum hr={hr}");
        Marshal.ThrowExceptionForHR(hr);
        devices.GetCount(out int count);
        WidgetDebug.Log($"device count={count}");

        Exception? lastError = null;
        for (int i = 0; i < count; i++)
        {
            devices.Item(i, out IMMDevice device);
            try
            {
                return TryDevice(device);
            }
            catch (Exception ex)
            {
                WidgetDebug.Log($"device {i} failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                lastError = ex;
            }
        }

        throw lastError ?? new InvalidOperationException("no usable render device");
    }

    private static WasapiLoopback TryDevice(IMMDevice device)
    {
        WidgetDebug.Log("MARKER v4 TryDevice");

        // 16-byte zero GUID for the audioSessionGuid parameter (passed by pointer).
        IntPtr sessionGuid = Marshal.AllocHGlobal(16);
        for (int i = 0; i < 16; i++) Marshal.WriteByte(sessionGuid + i, 0);

        // Fetch the device mix format from a throwaway client so each Initialize attempt
        // gets a pristine client (repeated failed Initialize can poison the instance).
        IntPtr pFormat = IntPtr.Zero;
        {
            IAudioClient probeClient = Activate(device);
            int hr3 = probeClient.GetMixFormat(out pFormat);
            WidgetDebug.Log($"  getmix hr={hr3} ptr={pFormat}");
            if (pFormat != IntPtr.Zero && hr3 == 0)
            {
                byte[] raw = new byte[40];
                Marshal.Copy(pFormat, raw, 0, 40);
                WidgetDebug.Log("  mixraw " + BitConverter.ToString(raw));
            }
        }

        var blobs = new List<(IntPtr Ptr, WAVEFORMATEX Fmt, string Desc)>();
        if (pFormat != IntPtr.Zero)
        {
            var mix = Marshal.PtrToStructure<WAVEFORMATEX>(pFormat);
            blobs.Add((pFormat, mix, $"mix tag={mix.wFormatTag} bits={mix.wBitsPerSample} ch={mix.nChannels} rate={mix.nSamplesPerSec}"));
        }

        blobs.Add((ExtensibleBlob(new Guid("00000003-0000-0010-8000-00AA00389B71"), 32, 2), new WAVEFORMATEX { wFormatTag = 65534, wBitsPerSample = 32, nChannels = 2 }, "ext float32"));
        blobs.Add((ExtensibleBlob(new Guid("00000001-0000-0010-8000-00AA00389B71"), 16, 2), new WAVEFORMATEX { wFormatTag = 65534, wBitsPerSample = 16, nChannels = 2 }, "ext pcm16"));
        blobs.Add((PlainBlob(1, 16, 2), new WAVEFORMATEX { wFormatTag = 1, wBitsPerSample = 16, nChannels = 2 }, "plain pcm16"));
        blobs.Add((PlainBlob(3, 32, 2), new WAVEFORMATEX { wFormatTag = 3, wBitsPerSample = 32, nChannels = 2 }, "plain float32"));

        const uint loopback = 0x00020000;
        const uint autoConv = 0x80000000;
        Exception? initError = null;
        foreach ((IntPtr ptr, WAVEFORMATEX fmt, string desc) in blobs)
        {
            // NAudio's proven loopback recipe: shared mode, buf=0/period=0 (device defaults).
            foreach ((uint flags, ulong buf, ulong per) in new[] { (loopback, 0UL, 0UL), (loopback | autoConv, 0UL, 0UL), (loopback, 300000UL, 100000UL) })
            {
                IAudioClient client;
                try
                {
                    client = Activate(device);
                }
                catch (Exception ex)
                {
                    WidgetDebug.Log($"  activate failed for {desc}: {ex.Message}");
                    continue;
                }

                int initHr = client.Initialize(0, flags, buf, per, ptr, sessionGuid);
                WidgetDebug.Log($"  init {desc} flags={flags:X8} buf={buf} hr={initHr:X8}");
                if (initHr == 0)
                {
                    var capIid = typeof(IAudioCaptureClient).GUID;
                    int svcHr = client.GetService(ref capIid, out IntPtr capPtr);
                    WidgetDebug.Log($"  getservice hr={svcHr:X8} ptr={(capPtr == IntPtr.Zero ? "null" : capPtr.ToString("X"))}");
                    if (svcHr != 0 || capPtr == IntPtr.Zero)
                    {
                        initError = new InvalidOperationException($"no capture service {svcHr:X8}");
                        break;
                    }

                    int startHr = client.Start();
                    WidgetDebug.Log($"  start hr={startHr:X8}");
                    if (startHr != 0)
                    {
                        initError = new InvalidOperationException($"Start failed {startHr:X8}");
                        break;
                    }

                    var capture = (IAudioCaptureClient)Marshal.GetObjectForIUnknown(capPtr);
                    WidgetDebug.Log($"  started tag={fmt.wFormatTag} bits={fmt.wBitsPerSample} ch={fmt.nChannels}");
                    Marshal.FreeHGlobal(sessionGuid);
                    return new WasapiLoopback(client, capture, fmt);
                }

                initError = new InvalidOperationException($"Initialize {desc} failed {initHr:X8}");
            }
        }

        Marshal.FreeHGlobal(sessionGuid);
        throw initError ?? new InvalidOperationException("no usable layout");
    }

    private static IAudioClient Activate(IMMDevice device)
    {
        var clientIid = typeof(IAudioClient).GUID;
        int hr = device.Activate(ref clientIid, 1 /* CLSCTX_ALL */, IntPtr.Zero, out object obj);
        if (hr != 0 || obj is null)
        {
            Marshal.ThrowExceptionForHR(hr);
        }

        return (IAudioClient)obj;
    }

    // WAVEFORMATEXTENSIBLE: WAVEFORMATEX(18) + ValidBits(2) + ChannelMask(4) + SubFormat GUID(16).
    private static IntPtr ExtensibleBlob(Guid sub, int bits, int ch)
    {
        int blockAlign = bits / 8 * ch;
        IntPtr blob = Marshal.AllocHGlobal(40);
        var f = new WAVEFORMATEX
        {
            wFormatTag = 65534,
            nChannels = (ushort)ch,
            nSamplesPerSec = 48000,
            nAvgBytesPerSec = (uint)(48000 / 8 * bits * ch),
            nBlockAlign = (ushort)blockAlign,
            wBitsPerSample = (ushort)bits,
            cbSize = 22,
        };
        Marshal.StructureToPtr(f, blob, false);
        Marshal.WriteInt16(blob + 18, (short)bits); // ValidBitsPerSample
        Marshal.WriteInt32(blob + 20, ch == 1 ? 4 : 3); // dwChannelMask
        byte[] guidBytes = sub.ToByteArray();
        Marshal.WriteInt64(blob + 24, BitConverter.ToInt64(guidBytes, 0));
        Marshal.WriteInt64(blob + 32, BitConverter.ToInt64(guidBytes, 8));
        return blob;
    }

    private static IntPtr PlainBlob(ushort tag, int bits, int ch)
    {
        IntPtr blob = Marshal.AllocHGlobal(18);
        var f = new WAVEFORMATEX
        {
            wFormatTag = tag,
            nChannels = (ushort)ch,
            nSamplesPerSec = 48000,
            nAvgBytesPerSec = (uint)(48000 / 8 * bits * ch),
            nBlockAlign = (ushort)(bits / 8 * ch),
            wBitsPerSample = (ushort)bits,
            cbSize = 0,
        };
        Marshal.StructureToPtr(f, blob, false);
        return blob;
    }

    /// <summary>Reads available loopback data into <paramref name="buffer"/>; returns bytes read.</summary>
    public int Read(byte[] buffer, int maxBytes)
    {
        int hr = _capture.GetBuffer(out IntPtr pData, out uint frames, out uint flags, out ulong _dpos, out ulong _qpos);
        if (hr != 0 || frames == 0 || pData == IntPtr.Zero)
        {
            return 0;
        }

        int bytes = Math.Min((int)frames * _format.nBlockAlign, maxBytes);
        Marshal.Copy(pData, buffer, 0, bytes);
        _capture.ReleaseBuffer((uint)(bytes / _format.nBlockAlign));
        return bytes;
    }

    public void Dispose()
    {
        try
        {
            _client.Stop();
        }
        catch (Exception)
        {
            // best effort
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct WAVEFORMATEX
{
    public ushort wFormatTag;
    public ushort nChannels;
    public uint nSamplesPerSec;
    public uint nAvgBytesPerSec;
    public ushort nBlockAlign;
    public ushort wBitsPerSample;
    public ushort cbSize;
}

[ComImport]
[Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumerator { }

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal interface IMMDeviceEnumerator
{
    [PreserveSig]
    int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);

    [PreserveSig]
    int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);

    [PreserveSig]
    int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);

    [PreserveSig]
    int RegisterEndpointNotificationCallback(IntPtr client);

    [PreserveSig]
    int UnregisterEndpointNotificationCallback(IntPtr client);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
internal interface IMMDeviceCollection
{
    [PreserveSig]
    int GetCount(out int count);

    [PreserveSig]
    int Item(int index, out IMMDevice device);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal interface IMMDevice
{
    [PreserveSig]
    int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
internal interface IAudioClient
{
    [PreserveSig]
    int Initialize(int shareMode, uint streamFlags, ulong bufferDuration, ulong period, IntPtr format, IntPtr sessionGuid);

    [PreserveSig]
    int GetBufferSize(out uint bufferSize);

    [PreserveSig]
    int GetStreamLatency(out long latency);

    [PreserveSig]
    int GetCurrentPadding(out int currentPadding);

    [PreserveSig]
    int IsFormatSupported(int shareMode, IntPtr pFormat, out IntPtr closestMatchFormat);

    [PreserveSig]
    int GetMixFormat(out IntPtr format);

    [PreserveSig]
    int GetDevicePeriod(out ulong defaultPeriod, out ulong minimumPeriod);

    [PreserveSig]
    int Start();

    [PreserveSig]
    int Stop();

    [PreserveSig]
    int Reset();

    [PreserveSig]
    int SetEventHandle(IntPtr eventHandle);

    [PreserveSig]
    int GetService(ref Guid iid, out IntPtr ifacePtr);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
internal interface IAudioCaptureClient
{
    [PreserveSig]
    int GetBuffer(out IntPtr pData, out uint numFrames, out uint flags, out ulong devicePos, out ulong qpcPos);

    [PreserveSig]
    int ReleaseBuffer(uint frames);

    [PreserveSig]
    int GetNextPacketSize(out uint numFrames);
}