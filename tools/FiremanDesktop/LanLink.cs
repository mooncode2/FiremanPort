using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace FiremanDesktop
{
    internal sealed class LanLink
    {
        internal const int DefaultPort = 27631;
        internal const int MaxPayload = 128 * 1024;
        internal const byte Start = 1, Lobby = 2, Input = 3, State = 4, Heartbeat = 5, Ready = 6;
        private const int Signature = 0x314e4d46; // FMN1

        internal sealed class Packet
        {
            internal byte Kind;
            internal byte[] Body;
        }

        private readonly object gate = new object();
        private readonly Queue<Packet> inbound = new Queue<Packet>();
        private readonly Queue<Packet> outbound = new Queue<Packet>();
        private Packet nextState, nextInput, receivedState, receivedInput;
        private LanSocket listener;
        private LanSocket client;
        private volatile bool connected, stopped;
        private volatile string failure;
        internal bool Connected { get { return connected && !stopped; } }
        internal string Failure { get { return failure; } }

        internal void Host(int port)
        {
            listener = LanSocket.Listen(port);
            Run(delegate
            {
                try { Exchange(listener.Accept()); }
                catch (IOException) { End("connection"); }
                catch (ObjectDisposedException) { End("connection"); }
            });
        }

        internal void Join(string address, int port)
        {
            Run(delegate
            {
                try
                {
                    foreach (IPAddress ip in LanSocket.Resolve(address))
                    {
                        byte[] bytes = ip.GetAddressBytes();
                        if (bytes.Length != 4) continue;
                        LanSocket socket = LanSocket.Open();
                        if (!Attach(socket)) return;
                        if (socket.Connect(bytes, port)) { Exchange(socket); return; }
                        socket.Stop();
                    }
                    End("connection");
                }
                catch (IOException) { End("connection"); }
                catch (SocketException) { End("connection"); }
                catch (ObjectDisposedException) { End("connection"); }
                catch (ArgumentException) { End("connection"); }
            });
        }

        private static void Run(ThreadStart action)
        {
            var thread = new Thread(action);
            thread.IsBackground = true;
            thread.Start();
        }

        private bool Attach(LanSocket socket)
        {
            lock (gate)
            {
                if (stopped) { socket.Close(); return false; }
                client = socket;
                return true;
            }
        }

        private void Exchange(LanSocket socket)
        {
            if (!Attach(socket)) return;
            try
            {
                socket.Configure();
                socket.Transfer(BitConverter.GetBytes(Signature), true);
                var signature = new byte[4];
                socket.Transfer(signature, false);
                if (BitConverter.ToInt32(signature, 0) != Signature) { End("version"); return; }
                connected = true;
                Run(delegate { WriteLoop(socket); });
                var header = new byte[5];
                while (!stopped)
                {
                    socket.Transfer(header, false);
                    byte kind = header[0];
                    int count = BitConverter.ToInt32(header, 1);
                    if (kind < Start || kind > Ready || count < 0 || count > MaxPayload ||
                        (kind == Heartbeat && count != 0))
                    {
                        End("version");
                        return;
                    }
                    byte[] body = new byte[count];
                    socket.Transfer(body, false);
                    if (kind == Heartbeat) continue;
                    lock (gate)
                    {
                        var packet = new Packet { Kind = kind, Body = body };
                        if (kind == State) receivedState = packet;
                        else if (kind == Input) receivedInput = packet;
                        else
                        {
                            if (inbound.Count >= 24) { End("version"); return; }
                            inbound.Enqueue(packet);
                        }
                    }
                }
            }
            catch (IOException) { End("connection"); }
            catch (SocketException) { End("connection"); }
            catch (ObjectDisposedException) { End("connection"); }
        }

        private void WriteLoop(LanSocket socket)
        {
            try
            {
                while (!stopped)
                {
                    Packet packet;
                    lock (gate)
                    {
                        if (stopped) return;
                        if (outbound.Count == 0 && nextState == null && nextInput == null)
                            Monitor.Wait(gate, 1000);
                        if (stopped) return;
                        if (outbound.Count > 0) packet = outbound.Dequeue();
                        else if (nextInput != null) { packet = nextInput; nextInput = null; }
                        else if (nextState != null) { packet = nextState; nextState = null; }
                        else packet = null;
                    }
                    byte[] header = new byte[5];
                    header[0] = packet == null ? Heartbeat : packet.Kind;
                    if (packet != null) Buffer.BlockCopy(BitConverter.GetBytes(packet.Body.Length), 0, header, 1, 4);
                    socket.Transfer(header, true);
                    if (packet != null) socket.Transfer(packet.Body, true);
                }
            }
            catch (IOException) { End("connection"); }
            catch (SocketException) { End("connection"); }
            catch (ObjectDisposedException) { End("connection"); }
        }

        internal Packet Read()
        {
            lock (gate)
            {
                if (inbound.Count > 0) return inbound.Dequeue();
                if (receivedInput != null)
                {
                    Packet packet = receivedInput;
                    receivedInput = null;
                    return packet;
                }
                Packet state = receivedState;
                receivedState = null;
                return state;
            }
        }

        internal void Send(byte kind, byte[] body)
        {
            lock (gate)
            {
                if (!Connected) return;
                var entry = new Packet { Kind = kind, Body = body };
                if (kind == State) nextState = entry;
                else if (kind == Input) nextInput = entry;
                else
                {
                    if (outbound.Count >= 24) { End("version"); return; }
                    outbound.Enqueue(entry);
                }
                Monitor.Pulse(gate);
            }
        }

        internal void End(string reason)
        {
            lock (gate)
            {
                if (stopped) return;
                failure = reason;
                stopped = true;
                if (listener != null) listener.Stop();
                if (client != null) client.Stop();
                Monitor.Pulse(gate);
            }
        }
    }
}
