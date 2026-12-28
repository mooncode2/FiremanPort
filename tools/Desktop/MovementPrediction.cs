using System;

// Unity runs the guest's normal Pompier physics immediately. At the start of
// each input interval we save the result of the preceding interval. The host
// echoes that boundary, so network transit time is not a position error.
internal sealed class MovementPrediction
{
    struct Sample
    {
        public float x, y, water;
    }

    readonly Sample[] history = new Sample[256];
    int sent, confirmed, waterAck;
    public int Sent => sent;
    float appliedWater;
    float appliedX, appliedY, remainingX, remainingY;

    public int Record(float x, float y, float water = 1)
    {
        // Store in a coordinate system independent of corrections applied since
        // the command was sent. This prevents paying back the same error twice.
        int sequence = ++sent;
        history[sequence % history.Length] = new Sample { x = x - appliedX, y = y - appliedY, water = water - appliedWater };
        return sequence;
    }

    public void Rebase()
    {
        confirmed = waterAck = sent;
        appliedWater = 0;
        appliedX = appliedY = remainingX = remainingY = 0;
    }

    // False requests an authoritative reset (lost history, portal or divergence
    // exceeding two tiles). Ordinary movement keeps all unacknowledged motion.
    public bool Confirm(int sequence, float x, float y)
    {
        if (sequence <= confirmed) return true;
        if (sequence > sent || sent - sequence >= history.Length) return false;
        confirmed = sequence;
        var previous = history[sequence % history.Length];
        float dx = x - (previous.x + appliedX);
        float dy = y - (previous.y + appliedY);
        if (Math.Abs(dx) > 100 || Math.Abs(dy) > 100) return false;
        // Ignore sub-step discrepancies between the two physics clocks.
        remainingX = Math.Abs(dx) > 3 ? dx : 0;
        remainingY = Math.Abs(dy) > 4 ? dy : 0;
        return true;
    }

    // Reconcile at the same input boundary as movement. Overwriting today's
    // tank with an older sample delays jetpack exhaustion by a round trip.
    public float ReconcileWater(int sequence, float amount, float current)
    {
        if (sequence <= waterAck || sequence != confirmed) return current;
        waterAck = sequence;
        float error = amount - (history[sequence % history.Length].water + appliedWater);
        if (Math.Abs(error) < .015f) return current;
        float result = current + error;
        result = result > 1 ? 1 : result < 0 ? 0 : result;
        appliedWater += result - current;
        return result;
    }

    static float Limit(float n, float max) => n > max ? max : n < -max ? -max : n;

    public void Step(float seconds, out float x, out float y)
    {
        float blend = seconds / (.10f + seconds);
        // Bound corrections even if a packet arrives after a long stall.
        float limit = 120f * seconds;
        x = Limit(remainingX * blend, limit);
        y = Limit(remainingY * blend, limit);
        remainingX -= x;
        remainingY -= y;
        appliedX += x;
        appliedY += y;
    }
}
