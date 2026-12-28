using System;
using System.IO;

// Both peers keep the ordered TCP connection. The guest initiates UDP to
// the same port, so only the host needs a known inbound port.
internal sealed partial class LanLink
{
    const int Header = 28, MaxMotion = 96;
    readonly byte[] endpoint;
    readonly byte[] tcpPeer = new byte[16], sender = new byte[16];
    readonly byte[] outgoing = new byte[Header + MaxMotion], incoming = new byte[Header + MaxMotion + 1];
    int udp = -1, sent, received, echoed;
    bool paired;
    float lastAck, nextProbe;

    void CloseUdp()
    {
        if (udp >= 0) Native.close(udp);
        udp = -1;
        paired = false;
    }

    byte[] Hello()
    {
        var hello = new byte[20];
        hello[0] = 70; hello[1] = 77; hello[2] = Protocol;
        try
        {
            udp = Native.socket(2, 2 | Flags, 17);
            if (udp < 0) return hello;
#if FIREMAN_MAC
            int socket = udp;
            udp = -1; // Configure closes the socket on failure.
            Configure(socket);
            udp = socket;
#endif
            if (guest)
            {
                if (Native.connect(udp, endpoint, 16) != 0) { CloseUdp(); return hello; }
                paired = true;
            }
            else
            {
                int size = 16;
                if (Native.bind(udp, endpoint, 16) != 0 || Native.getpeername(fd, tcpPeer, ref size) != 0 || size != 16)
                { CloseUdp(); return hello; }
                // A fresh session cookie prevents packets from a previous room
                // (or another player behind the same address) joining this one.
                using (var random = File.OpenRead("/dev/urandom"))
                    if (random.Read(hello, 4, 16) != 16) { CloseUdp(); return hello; }
                Buffer.BlockCopy(hello, 4, outgoing, 4, 16);
            }
            hello[3] = 1;
        }
        catch (IOException) { CloseUdp(); }
        catch (UnauthorizedAccessException) { CloseUdp(); }
        catch (NotSupportedException) { CloseUdp(); }
        catch (EntryPointNotFoundException) { CloseUdp(); }
        return hello;
    }

    void AcceptHello(byte[] hello)
    {
        if (hello[3] != 1) { CloseUdp(); return; }
        if (guest) Buffer.BlockCopy(hello, 4, outgoing, 4, 16);
        outgoing[0] = 70; outgoing[1] = 77; outgoing[2] = Protocol;
        outgoing[3] = (byte)(guest ? 1 : 0);
    }

    // An advancing echo proves that our own traffic is reaching the peer.
    // Merely receiving packets would miss a one-way outage.
    public bool UdpActive(float now) => paired && echoed > 0 && now - lastAck < .18f;

    static void WriteInt(byte[] data, int index, int value)
    {
        for (int i = 0; i < 4; i++) data[index + i] = (byte)(value >> (8 * i));
    }

    public bool SendMotion(float now, byte[] payload)
    {
        if (!ready || !paired || payload.Length > MaxMotion) return false;
        // During an outage only send probes; the caller carries live input
        // over TCP until a fresh two-way acknowledgement arrives.
        if (payload.Length != 0 && !UdpActive(now)) return false;
        WriteInt(outgoing, 20, ++sent);
        WriteInt(outgoing, 24, received);
        Buffer.BlockCopy(payload, 0, outgoing, Header, payload.Length);
        nextProbe = now + .06f;
        int size = Header + payload.Length;
        return Native.send(udp, outgoing, size, SendFlags) == size && UdpActive(now);
    }

    static readonly byte[] Probe = new byte[0];
    public void PollMotion(float now, Action<byte[]> onMotion)
    {
        if (!ready || udp < 0) return;
        for (int i = 0; i < 32; i++)
        {
            int size = 16;
            int n = paired ? Native.recv(udp, incoming, incoming.Length, 0) :
                Native.recvfrom(udp, incoming, incoming.Length, 0, sender, ref size);
            if (n < 0) break;
            if (n < Header || n > Header + MaxMotion || incoming[3] != (guest ? 0 : 1)) continue;
            bool valid = true;
            for (int j = 0; j < 20; j++)
                if (j != 3 && incoming[j] != outgoing[j]) valid = false;
            if (!valid) continue;
            int sequence = BitConverter.ToInt32(incoming, 20);
            int ack = BitConverter.ToInt32(incoming, 24);
            if (sequence <= received || ack < 0 || ack > sent) continue;
            if (!paired)
            {
                if (size != 16) continue;
                for (int j = 4; j < 8; j++) if (sender[j] != tcpPeer[j]) valid = false;
                if (!valid || Native.connect(udp, sender, 16) != 0) continue;
                paired = true;
            }
            received = sequence;
            if (ack > echoed) { echoed = ack; lastAck = now; }
            if (n == Header) continue;
            var data = new byte[n - Header];
            Buffer.BlockCopy(incoming, Header, data, 0, data.Length);
            onMotion(data);
        }
        if (paired && now >= nextProbe) SendMotion(now, Probe);
    }
}
