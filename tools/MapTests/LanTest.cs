using System.Reflection;

// Exercise the shipped Mono DLL, including the libc bindings emitted by Cecil.
// Nothing in LanLink depends on the Unity scene or on an installed Unity editor.
internal static class LanTest
{
    public static void Run()
    {
        Exercise(false);
        using var occupied = new System.Net.Sockets.UdpClient(27185);
        Exercise(true);
    }

    static void Exercise(bool blocked)
    {
        var dll = Assembly.LoadFrom("dist/linux-x86_64/Fireman_Data/Managed/FiremanDesktop.dll");
        var type = dll.GetType("LanLink", true);
        using var host = (IDisposable)Activator.CreateInstance(type, new object[] { null });
        using var guest = (IDisposable)Activator.CreateInstance(type, "127.0.0.1");
        var poll = type.GetMethod("Poll");
        var send = type.GetMethod("Send");
        var ready = type.GetField("ready");
        List<byte[]> receivedByHost = new(), receivedByGuest = new();
        void Until(Func<bool> done)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!done())
            {
                if (timer.ElapsedMilliseconds > 3000) throw new TimeoutException();
                poll.Invoke(host, new object[] { (Action<byte[]>)receivedByHost.Add });
                poll.Invoke(guest, new object[] { (Action<byte[]>)receivedByGuest.Add });
                Thread.Sleep(1);
            }
        }
        Until(() => (bool)ready.GetValue(host) && (bool)ready.GetValue(guest));
        var map = new byte[FireMap.MaxBytes];
        new Random(7).NextBytes(map);
        byte[] keys = { 4, 1, 9 }, end = { 2 };
        send.Invoke(host, new object[] { map });
        send.Invoke(host, new object[] { end });
        send.Invoke(guest, new object[] { keys });
        Until(() => receivedByHost.Count == 1 && receivedByGuest.Count == 2);
        if (!receivedByHost[0].SequenceEqual(keys) || !receivedByGuest[0].SequenceEqual(map) ||
            !receivedByGuest[1].SequenceEqual(end)) throw new Exception("Unexpected packet");
        Console.WriteLine("LAN handshake, full-size payload, packet boundaries and input passed");

        var motion = type.GetMethod("SendMotion");
        var udp = type.GetMethod("PollMotion");
        var active = type.GetMethod("UdpActive");
        float now = 0;
        bool Active(object peer) => (bool)active.Invoke(peer, new object[] { now });
        bool Send(object peer, byte[] frame) => (bool)motion.Invoke(peer, new object[] { now, frame });
        void Pump(object peer, List<byte[]> inbox) =>
            udp.Invoke(peer, new object[] { now, (Action<byte[]>)inbox.Add });
        void Exchange()
        {
            for (int i = 0; i < 20 && !(Active(host) && Active(guest)); i++)
            {
                now += .05f;
                Pump(guest, receivedByGuest);
                Pump(host, receivedByHost);
                Thread.Sleep(1);
            }
            if (!Active(host) || !Active(guest)) throw new Exception("UDP pairing failed");
        }
        if (blocked)
        {
            if (Send(guest, keys) || Active(host) || Active(guest)) throw new Exception("Expected TCP fallback");
            Console.WriteLine("Occupied UDP port: TCP fallback passed");
            return;
        }
        Exchange();
        receivedByGuest.Clear();
        receivedByHost.Clear();
        if (!Send(guest, keys) || !Send(host, end)) throw new Exception("UDP not active");
        Pump(host, receivedByHost);
        Pump(guest, receivedByGuest);
        if (!receivedByHost.Single().SequenceEqual(keys) || !receivedByGuest.Single().SequenceEqual(end))
            throw new Exception("UDP payload mismatch");
        now += .8f;
        if (Active(host) || Active(guest) || Send(guest, keys)) throw new Exception("UDP timeout failed");
        Exchange();
        Console.WriteLine("UDP pairing, bidirectional motion, timeout and recovery passed");
    }
}
