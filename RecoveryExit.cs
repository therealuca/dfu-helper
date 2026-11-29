using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace DfuGuide
{
    internal enum RecoveryExitResult { Unavailable, Multiple, Requested }

    internal static class RecoveryExit
    {
        private static readonly Guid IBootInterface = new Guid("ed82a167-d61a-4af6-9ab6-11e52236c576");
        private const uint PresentOnly = 0, UsbControlRequest = 0x2200A0;
        private const uint OpenExisting = 3, ShareReadWrite = 3, ReadWrite = 0xC0000000, OverlappedIo = 0x40000000;
        private const int IoPending = 997, SetupLength = 8;

        internal static RecoveryExitResult Request()
        {
            string[] paths = PresentRecoveryPaths();
            if (paths.Length == 0) return RecoveryExitResult.Unavailable;
            if (paths.Length > 1) return RecoveryExitResult.Multiple;

            using (var handle = CreateFileW(paths[0], ReadWrite, ShareReadWrite, IntPtr.Zero, OpenExisting,
                OverlappedIo, IntPtr.Zero))
            {
                if (handle.IsInvalid) return RecoveryExitResult.Unavailable;
                return Request(command => Send(handle, command));
            }
        }

        internal static RecoveryExitResult Request(Func<string, bool> send)
        {
            if (!send("setenv auto-boot true") || !send("saveenv"))
                return RecoveryExitResult.Unavailable;

            // On reboot the device can disappear before a USB response arrives.
            send("reboot");
            return RecoveryExitResult.Requested;
        }

        private static string[] PresentRecoveryPaths()
        {
            var guid = IBootInterface;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                uint length;
                if (CM_Get_Device_Interface_List_SizeW(out length, ref guid, null, PresentOnly) != 0 || length <= 1)
                    return new string[0];
                var buffer = new char[length];
                if (CM_Get_Device_Interface_ListW(ref guid, null, buffer, length, PresentOnly) == 0)
                    return new string(buffer).Split('\0').Where(IsRecoveryPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            }
            return new string[0];
        }

        internal static bool IsRecoveryPath(string path)
        {
            const string prefix = @"\\?\USB#VID_05AC&PID_";
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                path.Length <= prefix.Length + 4) return false;
            string id = path.Substring(prefix.Length, 4);
            char next = path[prefix.Length + 4];
            return (next == '#' || next == '&') &&
                (id == "1280" || id == "1281" || id == "1282" || id == "1283");
        }

        internal static byte[] ControlPacket(string command)
        {
            byte[] data = Encoding.ASCII.GetBytes(command + "\0");
            var packet = new byte[SetupLength + data.Length];
            packet[0] = 0x40;
            packet[6] = (byte)data.Length;
            Buffer.BlockCopy(data, 0, packet, SetupLength, data.Length);
            return packet;
        }

        private static bool Send(SafeFileHandle handle, string command)
        {
            byte[] packet = ControlPacket(command);
            var buffer = GCHandle.Alloc(packet, GCHandleType.Pinned);
            try
            {
                using (var completed = new EventWaitHandle(false, EventResetMode.ManualReset))
                {
                    var state = new IoState { Event = completed.SafeWaitHandle.DangerousGetHandle() };
                    uint amount;
                    IntPtr data = buffer.AddrOfPinnedObject();
                    if (!DeviceIoControl(handle, UsbControlRequest, data, (uint)packet.Length, data,
                        (uint)packet.Length, IntPtr.Zero, ref state) && Marshal.GetLastWin32Error() != IoPending)
                        return false;

                    if (!GetOverlappedResultEx(handle, ref state, out amount, 1500, false))
                    {
                        // Keep the packet and state valid until the driver finishes cancellation.
                        CancelIoEx(handle, ref state);
                        GetOverlappedResult(handle, ref state, out amount, true);
                        return false;
                    }
                    return amount >= packet.Length;
                }
            }
            finally { buffer.Free(); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IoState
        {
            internal IntPtr Internal, InternalHigh;
            internal uint Offset, OffsetHigh;
            internal IntPtr Event;
        }

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_Interface_List_SizeW(out uint length, ref Guid guid, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint CM_Get_Device_Interface_ListW(ref Guid guid, string id, [Out] char[] buffer, uint length, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, uint sharing, IntPtr attributes,
            uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle file, uint code, IntPtr input, uint inputSize,
            IntPtr output, uint outputSize, IntPtr received, ref IoState state);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetOverlappedResultEx(SafeFileHandle file, ref IoState state, out uint transferred,
            uint milliseconds, bool alertable);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetOverlappedResult(SafeFileHandle file, ref IoState state, out uint transferred, bool wait);
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CancelIoEx(SafeFileHandle file, ref IoState state);
    }
}
