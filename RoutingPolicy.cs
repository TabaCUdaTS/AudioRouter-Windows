using System.Runtime.InteropServices;

namespace AudioRouter;

// The internal Windows audio-policy WinRT class is not a public supported API.
// ABI identifiers and slot layout cross-checked against EarTrumpet interop definitions:
// https://github.com/File-New-Project/EarTrumpet/tree/master/EarTrumpet/Interop
// All audio remains in the ordinary Windows engine. No capture, driver or elevation.
internal sealed class RoutingPolicy : IDisposable
{
    private IntPtr factory;
    private bool uninitialize;
    private const string Prefix = @"\\?\SWD#MMDEVAPI#";
    private const string Suffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
    private const int SetSlot = 25, GetSlot = 26;
    private const int Render = 0;
    private static readonly int[] Roles = [0, 1]; // Console and Multimedia.

    [DllImport("combase.dll")] private static extern int RoInitialize(uint type);
    [DllImport("combase.dll")] private static extern void RoUninitialize();
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(IntPtr name, ref Guid iid, out IntPtr result);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string text, uint length, out IntPtr handle);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(IntPtr handle);
    [DllImport("combase.dll")] private static extern IntPtr WindowsGetStringRawBuffer(IntPtr handle, out uint length);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetEndpoint(IntPtr self, uint pid, int flow, int role, IntPtr endpoint);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetEndpoint(IntPtr self, uint pid, int flow, int role, out IntPtr endpoint);

    private static IntPtr StringHandle(string value)
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(value, (uint)value.Length, out var ptr));
        return ptr;
    }

    public RoutingPolicy()
    {
        // WPF runs on a single-thread apartment. Keep all calls on that thread.
        int hr = RoInitialize(0);
        if (hr >= 0) uninitialize = true;
        else if (hr != unchecked((int)0x80010106)) Marshal.ThrowExceptionForHR(hr);
        try
        {
            IntPtr name = StringHandle("Windows.Media.Internal.AudioPolicyConfig");
            try
            {
                // Query the factory for each known ABI rather than guessing from OS version.
                foreach (var id in new[] { "ab3d4648-e242-459f-b02f-541c70306324", "2a59116d-6c4f-45e0-a74f-707e3fef9258" })
                {
                    var iid = new Guid(id);
                    hr = RoGetActivationFactory(name, ref iid, out factory);
                    if (hr >= 0 && factory != IntPtr.Zero) return;
                    if (factory != IntPtr.Zero) { Marshal.Release(factory); factory = IntPtr.Zero; }
                }
                throw new NotSupportedException($"Política de áudio indisponível (0x{hr:X8}).");
            }
            finally { WindowsDeleteString(name); }
        }
        catch { Dispose(); throw; }
    }

    private T Method<T>(int slot) where T : Delegate
    {
        if (factory == IntPtr.Zero) throw new ObjectDisposedException(nameof(RoutingPolicy));
        var table = Marshal.ReadIntPtr(factory);
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(table, slot * IntPtr.Size));
    }
    private static string Unpack(string id)
    {
        if (id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) id = id[Prefix.Length..];
        if (id.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)) id = id[..^Suffix.Length];
        return id;
    }
    public string? Get(uint pid, int role = 1)
    {
        var fn = Method<GetEndpoint>(GetSlot);
        var endpoint = IntPtr.Zero;
        try
        {
            int hr = fn(factory, pid, Render, role, out endpoint);
            // Windows can return ERROR_NOT_FOUND when no preference exists.
            if (hr == unchecked((int)0x80070490)) return "";
            if (hr < 0) return null; // Unknown; not falsely reported as default.
            if (endpoint == IntPtr.Zero) return "";
            var ptr = WindowsGetStringRawBuffer(endpoint, out uint len);
            return Unpack(Marshal.PtrToStringUni(ptr, checked((int)len)) ?? "");
        }
        finally { if (endpoint != IntPtr.Zero) WindowsDeleteString(endpoint); }
    }

    public void Set(uint pid, string endpoint)
    {
        if (pid == 0) throw new ArgumentException("Sessão de sistema sem PID roteável.");
        IntPtr h = endpoint.Length == 0 ? IntPtr.Zero : StringHandle(Prefix + endpoint + Suffix);
        try
        {
            var fn = Method<SetEndpoint>(SetSlot);
            var errors = new List<string>();
            foreach (int role in Roles)
            {
                int hr = fn(factory, pid, Render, role, h);
                if (hr < 0) errors.Add($"papel {role}: 0x{hr:X8}");
            }
            if (errors.Count != 0) throw new InvalidOperationException(string.Join(", ", errors));
        }
        finally { if (h != IntPtr.Zero) WindowsDeleteString(h); }
    }

    public void Dispose()
    {
        if (factory != IntPtr.Zero) { Marshal.Release(factory); factory = IntPtr.Zero; }
        if (uninitialize) { RoUninitialize(); uninitialize = false; }
    }
}
