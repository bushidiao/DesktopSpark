using System.Runtime.InteropServices;

namespace Widgets.AudioViz;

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
        // eRender = 0, eConsole = 0.
        int hr = enumerator.GetDefaultAudioEndpoint(0, 0, out IMMDevice device);
        if (hr != 0)
        {
            Marshal.ThrowExceptionForHR(hr);
        }

        var clientIid = typeof(IAudioClient).GUID;
        device.Activate(ref clientIid, 1 /* CLSCTX_ALL */, IntPtr.Zero, out object obj);
        var client = (IAudioClient)obj;

        client.GetMixFormat(out IntPtr pFormat);
        var format = Marshal.PtrToStructure<WAVEFORMATEX>(pFormat);

        // Shared mode (2) + loopback (0x8). Zero durations = device default period.
        ulong zeroBuf = 0;
        ulong zeroPeriod = 0;
        hr = client.Initialize(2, 0x8, ref zeroBuf, ref zeroPeriod, ref format, IntPtr.Zero);
        if (hr != 0)
        {
            Marshal.ThrowExceptionForHR(hr);
        }

        var capIid = typeof(IAudioCaptureClient).GUID;
        client.GetService(ref capIid, out object capObj);
        var capture = (IAudioCaptureClient)capObj;
        client.Start();

        return new WasapiLoopback(client, capture, format);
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
    int Initialize(int shareMode, uint streamFlags, ref ulong bufferDuration, ref ulong period, ref WAVEFORMATEX format, IntPtr sessionGuid);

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
    int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
}

[ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
[Guid("C8ADBD64-E71E-48a0-A4DE-185C6AC77205")]
internal interface IAudioCaptureClient
{
    [PreserveSig]
    int GetBuffer(out IntPtr pData, out uint numFrames, out uint flags, out ulong devicePos, out ulong qpcPos);

    [PreserveSig]
    int ReleaseBuffer(uint frames);

    [PreserveSig]
    int GetNextPacketSize(out uint numFrames);
}