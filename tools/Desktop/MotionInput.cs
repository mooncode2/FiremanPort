// Each update carries the current buttons, aim and cumulative action edges.
// A short press survives loss of the packet containing the actual key-down.
// The same sequence space is used for fast packets and reliable backups.
internal sealed class MotionInput
{
    public int Sequence { get; private set; }
    public int Held { get; private set; }
    public int Edges { get; private set; }
    public float X { get; private set; }
    public float Y { get; private set; }
    byte jumps, shots;

    public void BeginFrame() { Edges = 0; }
    public void Release() { Held = Edges = 0; }

    public void Encode(byte[] data, int index, int keys, float x, float y)
    {
        int pressed = keys & ~Held;
        if ((pressed & 16) != 0) jumps++;
        if ((pressed & 32) != 0) shots++;
        Held = keys;
        data[index] = (byte)keys;
        data[index + 1] = (byte)(x < 0 ? 0 : 1);
        data[index + 2] = (byte)(y <= 0 ? 0 : y >= 1 ? 255 : y * 255 + .5f);
        data[index + 3] = jumps;
        data[index + 4] = shots;
    }

    public bool Accept(int sequence, byte[] data, int index)
    {
        if (sequence <= Sequence || index < 0 || data.Length - index < 5 ||
            data[index] > 63 || data[index + 1] > 1) return false;
        Sequence = sequence;
        int keys = data[index];
        Edges |= keys & ~Held;
        if (data[index + 3] != jumps) Edges |= 16;
        if (data[index + 4] != shots) Edges |= 32;
        Held = keys;
        X = data[index + 1] == 0 ? -1 : 1;
        Y = data[index + 2] / 255f;
        jumps = data[index + 3];
        shots = data[index + 4];
        return true;
    }
}
