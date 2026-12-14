using System;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace FiremanDesktop
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class LibcAttribute : Attribute
    {
        internal LibcAttribute() { }
        internal LibcAttribute(string entryPoint) { }
    }

    // Unity's Android Mono libraries stripped most managed socket operations.
    // The Linux player can use libc without replacing the game's framework assemblies.
    internal sealed class LanSocket : SafeHandle
    {
        private const int IPv4 = 2, StreamSocket = 1, NonBlocking = 2048, CloseOnExec = 524288;
        private const int SocketLevel = 1, TcpLevel = 6, NoSignal = 16384;

        private struct Poll
        {
            internal int Fd;
            internal short Events, Returned;
        }

        private struct Timeval { internal long Seconds, Microseconds; }

        #pragma warning disable 0649 // Filled by getifaddrs.
        private struct InterfaceAddress
        {
            internal IntPtr Next, Name;
            internal uint Flags;
            internal IntPtr Address, Mask, Broadcast, Data;
        }

        #pragma warning restore 0649

        #pragma warning disable 0626 // The desktop patcher supplies P/Invoke metadata for the stripped Mono profile.
        [Libc] private static extern int socket(int domain, int type, int protocol);
        [Libc] private static extern int close(IntPtr fd);
        [Libc] private static extern int shutdown(LanSocket fd, int how);
        [Libc] private static extern int bind(LanSocket fd, byte[] address, uint length);
        [Libc] private static extern int listen(LanSocket fd, int backlog);
        [Libc] private static extern int accept4(LanSocket fd, IntPtr address, IntPtr length, int flags);
        [Libc] private static extern int connect(LanSocket fd, byte[] address, uint length);
        [Libc] private static extern int poll(ref Poll descriptors, UIntPtr count, int timeout);
        [Libc] private static extern int fcntl(LanSocket fd, int operation, int flags);
        [Libc] private static extern int getsockopt(LanSocket fd, int level, int option, out int value, ref uint length);
        [Libc] private static extern int setsockopt(LanSocket fd, int level, int option, ref int value, uint length);
        [Libc("setsockopt")]
        private static extern int SetTimeout(LanSocket fd, int level, int option, ref Timeval value, uint length);
        [Libc] private static extern IntPtr send(LanSocket fd, IntPtr data, UIntPtr length, int flags);
        [Libc] private static extern IntPtr recv(LanSocket fd, IntPtr data, UIntPtr length, int flags);
        [Libc] private static extern int getifaddrs(out IntPtr addresses);
        [Libc] private static extern void freeifaddrs(IntPtr addresses);
        [Libc] private static extern IntPtr opendir(string path);
        [Libc] private static extern IntPtr readdir(IntPtr directory);
        [Libc] private static extern int closedir(IntPtr directory);
        [Libc] private static extern int rename(string source, string destination);

        #pragma warning restore 0626

        private LanSocket(int descriptor) : base(new IntPtr(-1), true)
        {
            SetHandle(new IntPtr(descriptor));
        }

        public override bool IsInvalid { get { return handle.ToInt64() < 0; } }
        protected override bool ReleaseHandle() { return close(handle) == 0; }

        private bool stopping;
        private readonly object shutdownGate = new object();
        internal void Stop()
        {
            lock (shutdownGate)
            {
                if (stopping) return;
                stopping = true;
                if (!IsInvalid) shutdown(this, 2);
                Close();
            }
        }

        internal static void ReplaceFile(string source, string destination)
        {
            if (rename(source, destination) != 0) throw new IOException("Cannot replace saved map");
        }

        internal static List<string> Files(string folder, string suffix)
        {
            IntPtr directory = opendir(folder);
            if (directory == IntPtr.Zero) throw new IOException("Cannot open maps folder");
            var paths = new List<string>();
            try
            {
                IntPtr entry;
                var name = new byte[256];
                while ((entry = readdir(directory)) != IntPtr.Zero)
                {
                    // Linux x86-64 dirent's d_name starts after inode, offset, reclen, and type.
                    int length = 0;
                    while (length < name.Length && (name[length] = Marshal.ReadByte(entry, 19 + length)) != 0)
                        length++;
                    string filename = Encoding.UTF8.GetString(name, 0, length);
                    if (filename.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                        paths.Add(Path.Combine(folder, filename));
                }
                return paths;
            }
            finally { closedir(directory); }
        }

        private static byte[] Address(byte[] ip, int port)
        {
            return new byte[] { IPv4, 0, (byte)(port >> 8), (byte)port, ip[0], ip[1], ip[2], ip[3],
                0, 0, 0, 0, 0, 0, 0, 0 };
        }

        internal static LanSocket Listen(int port)
        {
            var result = new LanSocket(socket(IPv4, StreamSocket | CloseOnExec, 0));
            try
            {
                if (result.IsInvalid) throw new IOException();
                int enabled = 1;
                setsockopt(result, SocketLevel, 2, ref enabled, 4); // SO_REUSEADDR
                if (bind(result, Address(new byte[4], port), 16) != 0 || listen(result, 1) != 0)
                    throw new IOException("Cannot bind LAN listener");
                return result;
            }
            catch (IOException) { result.Close(); throw; }
        }

        internal LanSocket Accept()
        {
            var accepted = new LanSocket(accept4(this, IntPtr.Zero, IntPtr.Zero, CloseOnExec));
            if (!accepted.IsInvalid) return accepted;
            accepted.Close();
            throw new IOException("Cannot accept LAN connection");
        }

        internal static LanSocket Open()
        {
            var socketHandle = new LanSocket(socket(IPv4, StreamSocket | CloseOnExec | NonBlocking, 0));
            if (!socketHandle.IsInvalid) return socketHandle;
            socketHandle.Close();
            throw new IOException("Cannot create LAN socket");
        }

        internal static IPAddress[] Resolve(string name)
        {
            IPAddress address;
            if (IPAddress.TryParse(name, out address)) return new[] { address };
            return Dns.GetHostAddresses(name);
        }

        internal bool Connect(byte[] ip, int port)
        {
            int result = connect(this, Address(ip, port), 16);
            if (result != 0)
            {
                if (Marshal.GetLastWin32Error() != 115) return false; // EINPROGRESS
                bool retained = false;
                try
                {
                    DangerousAddRef(ref retained);
                    var descriptor = new Poll { Fd = DangerousGetHandle().ToInt32(), Events = 4 };
                    uint size = 4;
                    int error;
                    if (poll(ref descriptor, new UIntPtr(1), 4500) != 1 ||
                        getsockopt(this, SocketLevel, 4, out error, ref size) != 0 || error != 0)
                        return false;
                }
                finally { if (retained) DangerousRelease(); }
            }
            return fcntl(this, 4, 0) == 0; // F_SETFL, blocking
        }

        internal void Configure()
        {
            int enabled = 1;
            var receiveTimeout = new Timeval { Seconds = 8 };
            var sendTimeout = new Timeval { Seconds = 5 };
            if (setsockopt(this, TcpLevel, 1, ref enabled, 4) != 0 ||
                SetTimeout(this, SocketLevel, 20, ref receiveTimeout, 16) != 0 ||
                SetTimeout(this, SocketLevel, 21, ref sendTimeout, 16) != 0)
                throw new IOException("Cannot configure LAN socket");
        }

        internal unsafe void Transfer(byte[] bytes, bool write)
        {
            if (bytes.Length == 0) return;
            fixed (byte* buffer = bytes)
            {
                int offset = 0;
                while (offset < bytes.Length)
                {
                    var pointer = new IntPtr(buffer + offset);
                    var size = new UIntPtr((uint)(bytes.Length - offset));
                    int count = (write ? send(this, pointer, size, NoSignal) : recv(this, pointer, size, 0)).ToInt32();
                    if (count < 0 && Marshal.GetLastWin32Error() == 4) continue; // EINTR
                    if (count <= 0) throw new IOException("LAN socket closed or timed out");
                    offset += count;
                }
            }
        }

        internal static string LocalAddress()
        {
            IntPtr first;
            if (getifaddrs(out first) != 0) return "127.0.0.1";
            try
            {
                for (IntPtr node = first; node != IntPtr.Zero;)
                {
                    var item = (InterfaceAddress)Marshal.PtrToStructure(node, typeof(InterfaceAddress));
                    node = item.Next;
                    if ((item.Flags & 9) != 1 || item.Address == IntPtr.Zero || Marshal.ReadInt16(item.Address) != IPv4)
                        continue;
                    var address = new byte[4];
                    Marshal.Copy(new IntPtr(item.Address.ToInt64() + 4), address, 0, address.Length);
                    return string.Join(".", Array.ConvertAll(address, delegate(byte part) { return part.ToString(); }));
                }
                return "127.0.0.1";
            }
            finally { freeifaddrs(first); }
        }
    }
}
