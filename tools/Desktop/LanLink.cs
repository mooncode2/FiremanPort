using static DesktopText;
using System;
using System.IO;

// Unity's stripped Mono profile lacks TcpClient, TcpListener and
// DllImportAttribute. DesktopPatch binds these declarations to libc at build time.
#pragma warning disable 0626
internal static class Native
{
    public static extern int socket(int family, int type, int protocol);
    public static extern int bind(int fd, byte[] address, int length);
    public static extern int listen(int fd, int backlog);
    public static extern int connect(int fd, byte[] address, int length);
#if FIREMAN_MAC
    public static extern int accept(int fd, IntPtr address, IntPtr length);
    public static extern int fcntl(int fd, int command, int value);
    public const int NameOffset = 21; // Darwin dirent with 64-bit inodes
#else
    public static extern int accept4(int fd, IntPtr address, IntPtr length, int flags);
    public const int NameOffset = 19; // Linux x86-64 dirent
#endif
    public static extern int setsockopt(int fd, int level, int option, ref int value, int size);
    public static extern int poll(int[] descriptor, int count, int timeout);
    public static extern int send(int fd, byte[] data, int length, int flags);
    public static extern int recv(int fd, byte[] data, int length, int flags);
    public static extern int getpeername(int fd, byte[] address, ref int length);
    public static extern int recvfrom(int fd, byte[] data, int length, int flags, byte[] address, ref int size);
    public static extern int close(int fd);
    public static extern IntPtr opendir(string path);
    public static extern IntPtr readdir(IntPtr directory);
    public static extern int closedir(IntPtr directory);
    public static extern int rename(string from, string to);
}
#pragma warning restore 0626

internal sealed partial class LanLink : IDisposable
{
    public const int Port = 27185;
    const byte Protocol = 4; // UDP motion and reliable world snapshots
    const int MaxPacket = FireMap.MaxBytes + 32;
#if FIREMAN_MAC
    const int Flags = 0, SocketLevel = 0xffff, ReuseAddress = 4, SendFlags = 0;
    static void Configure(int socket)
    {
        // Darwin has no accept4 or MSG_NOSIGNAL. Configure each new socket.
        int one = 1;
        if (Native.fcntl(socket, 4, 4) < 0 || // F_SETFL, O_NONBLOCK
            Native.fcntl(socket, 2, 1) < 0 || // F_SETFD, FD_CLOEXEC
            Native.setsockopt(socket, SocketLevel, 0x1022, ref one, 4) != 0) // SO_NOSIGPIPE
        {
            Native.close(socket);
            throw new IOException("TCP");
        }
    }
#else
    const int Flags = 0x80800, SocketLevel = 1, ReuseAddress = 2, SendFlags = 0x4000;
#endif
    int fd = -1, used, pending;
    readonly byte[] buffer = new byte[MaxPacket + 4], chunk = new byte[16384], queue = new byte[MaxPacket * 2];
    readonly int[] descriptor = new int[2];
    public bool guest, ready;
    public bool Connected { get; private set; }

    public LanLink(string address)
    {
        guest = address != null;
        var endpoint = new byte[16];
#if FIREMAN_MAC
        endpoint[0] = 16; // sin_len
        endpoint[1] = 2;  // sin_family
#else
        endpoint[0] = 2;
#endif
        endpoint[2] = Port >> 8;
        endpoint[3] = Port & 255;
        if (guest)
        {
            string[] parts = address.Trim().Split('.');
            if (parts.Length != 4) throw new FormatException(L("Нужен адрес IPv4", "Enter an IPv4 address"));
            for (int i = 0; i < 4; i++) endpoint[4 + i] = byte.Parse(parts[i]);
        }
        this.endpoint = endpoint;
        fd = Native.socket(2, 1 | Flags, 6);
        if (fd < 0) throw new IOException("TCP");
#if FIREMAN_MAC
        Configure(fd);
#endif
        if (guest) Native.connect(fd, endpoint, 16);
        else
        {
            int one = 1;
            Native.setsockopt(fd, SocketLevel, ReuseAddress, ref one, 4);
            if (Native.bind(fd, endpoint, 16) != 0 || Native.listen(fd, 1) != 0)
            { Dispose(); throw new IOException(L("Порт занят", "Port in use")); }
        }
    }

    int Events(int flags)
    {
        descriptor[0] = fd; descriptor[1] = flags;
        return Native.poll(descriptor, 1, 0) > 0 ? descriptor[1] >> 16 : 0;
    }

    public void Poll(Action<byte[]> receive)
    {
        if (!Connected)
        {
            if (guest)
            {
                int status = Events(4);
                if (status == 0) return;
                if ((status & 24) != 0) throw new IOException(L("Комната недоступна", "Room unavailable"));
            }
            else
            {
#if FIREMAN_MAC
                int client = Native.accept(fd, IntPtr.Zero, IntPtr.Zero);
                if (client >= 0) Configure(client);
#else
                int client = Native.accept4(fd, IntPtr.Zero, IntPtr.Zero, Flags);
#endif
                if (client < 0) return;
                Native.close(fd);
                fd = client;
            }
            int one = 1;
            Native.setsockopt(fd, 6, 1, ref one, 4);
            Connected = true;
            Send(Hello());
        }
        Flush();
        for (int i = 0; i < 32; i++)
        {
            int needed = 4;
            if (used >= 4)
            {
                int size = BitConverter.ToInt32(buffer, 0);
                if (size <= 0 || size > MaxPacket) throw new FormatException();
                needed += size;
            }
            if (used < needed)
            {
                if (Events(1) == 0) return;
                int n = Native.recv(fd, chunk, Math.Min(chunk.Length, needed - used), 0);
                if (n <= 0) throw new IOException(L("Напарник вышел", "Partner disconnected"));
                Buffer.BlockCopy(chunk, 0, buffer, used, n);
                used += n;
                continue;
            }
            var packet = new byte[used - 4];
            Buffer.BlockCopy(buffer, 4, packet, 0, packet.Length);
            used = 0;
            if (!ready)
            {
                if (packet.Length != 20 || packet[0] != 70 || packet[1] != 77 || packet[2] != Protocol)
                    throw new FormatException(L("Нужна одинаковая версия Fireman", "Both players need the same version of Fireman"));
                AcceptHello(packet);
                ready = true;
            }
            else receive(packet);
        }
    }

    public void Send(byte[] data)
    {
        if (!Connected) return;
        if (pending + data.Length + 4 > queue.Length) throw new IOException(L("Переполнение очереди", "Network queue full"));
        Buffer.BlockCopy(BitConverter.GetBytes(data.Length), 0, queue, pending, 4);
        Buffer.BlockCopy(data, 0, queue, pending + 4, data.Length);
        pending += 4 + data.Length;
        Flush();
    }

    void Flush()
    {
        if (pending == 0 || Events(4) == 0) return;
        int sent = Native.send(fd, queue, pending, SendFlags);
        if (sent <= 0) throw new IOException(L("Разрыв соединения", "Connection lost"));
        pending -= sent;
        if (pending != 0) Buffer.BlockCopy(queue, sent, queue, 0, pending);
    }

    public void Dispose()
    {
        CloseUdp();
        if (fd >= 0) Native.close(fd);
        fd = -1;
    }
}
