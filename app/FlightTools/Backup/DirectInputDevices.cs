using System.Runtime.InteropServices;

namespace FlightTools.Backup;

// The game controllers plugged in right now, exactly as DCS sees them: DirectInput's instance GUID (the ID in DCS's
// binding file names), the device name, and the USB VID/PID.
//
// Why ask DirectInput instead of only the registry: on a fresh Windows install the IDs are only handed out the first
// time a program lists the sticks. Asking here hands them out (Windows keeps them for every program after that, DCS
// included), so Restore works in one go, before DCS has ever been started.
// Read-only: it only lists devices; nothing is opened, acquired or changed.
public sealed record InputDevice(string Guid, string VidPid, string Name);

public static class DirectInputDevices
{
    [DllImport("dinput8.dll")]
    private static extern int DirectInput8Create(IntPtr hinst, uint version, ref Guid riid, out IntPtr ppv, IntPtr outer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? name);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumCallback(IntPtr instance, IntPtr context);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumDevicesFn(IntPtr self, uint devType, EnumCallback cb, IntPtr context, uint flags);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReleaseFn(IntPtr self);

    private static Guid IID_IDirectInput8W = new("BF798031-483A-4DA2-AA99-5D64ED369700");
    private const uint DirectInputVersion = 0x0800;
    private const uint AllDevices = 0;              // DI8DEVCLASS_ALL
    private const uint AttachedOnly = 1;            // DIEDFL_ATTACHEDONLY
    private const int TypeMouse = 0x12, TypeKeyboard = 0x13;

    // DIDEVICEINSTANCEW offsets
    private const int OffInstance = 4, OffProduct = 20, OffType = 36, OffInstanceName = 40;

    public static List<InputDevice> List()
    {
        var list = new List<InputDevice>();
        IntPtr di = IntPtr.Zero;
        try
        {
            if (DirectInput8Create(GetModuleHandle(null), DirectInputVersion, ref IID_IDirectInput8W, out di, IntPtr.Zero) < 0 || di == IntPtr.Zero)
                return list;
            var vtable = Marshal.ReadIntPtr(di);
            var enumDevices = Marshal.GetDelegateForFunctionPointer<EnumDevicesFn>(Marshal.ReadIntPtr(vtable, 4 * IntPtr.Size));

            EnumCallback cb = (p, _) =>
            {
                try
                {
                    var type = Marshal.ReadInt32(p, OffType) & 0xFF;
                    if (type is TypeMouse or TypeKeyboard) return 1;
                    var instance = ReadGuid(p, OffInstance);
                    var product = ReadGuid(p, OffProduct);
                    // For USB devices the product GUID's first field is PID << 16 | VID.
                    var d1 = BitConverter.ToUInt32(product.ToByteArray(), 0);
                    var vidPid = $"VID_{d1 & 0xFFFF:X4}&PID_{d1 >> 16:X4}";
                    var name = (Marshal.PtrToStringUni(p + OffInstanceName, 260) ?? "").Split('\0')[0];   // untrimmed: DCS keeps trailing spaces
                    list.Add(new InputDevice(instance.ToString("D").ToUpperInvariant(), vidPid, name));
                }
                catch (Exception) { }
                return 1;   // DIENUM_CONTINUE
            };
            enumDevices(di, AllDevices, cb, IntPtr.Zero, AttachedOnly);
            GC.KeepAlive(cb);
        }
        catch (Exception) { }
        finally
        {
            if (di != IntPtr.Zero)
                try { Marshal.GetDelegateForFunctionPointer<ReleaseFn>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(di), 2 * IntPtr.Size))(di); }
                catch (Exception) { }
        }
        return list;
    }

    private static Guid ReadGuid(IntPtr p, int offset)
    {
        var bytes = new byte[16];
        Marshal.Copy(p + offset, bytes, 0, 16);
        return new Guid(bytes);
    }
}
