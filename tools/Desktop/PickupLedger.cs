using System;
using System.Collections.Generic;

// A request refers to a spawn, not a slot in Unity's reusable object pool.
// An authoritative snapshot includes the last processed request and the
// remaining spawns. Never add a preview on top of an already confirmed award.
internal sealed class PickupLedger
{
    sealed class Claim
    {
        public int id, sequence, value;
    }
    readonly List<Claim> claims = new List<Claim>();
    int sent, acknowledged;
    bool settled;
    public int Total { get; private set; }
    public int Pending { get; private set; }

    public bool Has(int id)
    {
        foreach (var claim in claims) if (claim.id == id) return true;
        return false;
    }

    public int Request(int id, int value)
    {
        if (settled || Has(id)) return 0;
        claims.Add(new Claim { id = id, value = value, sequence = ++sent });
        Pending += value;
        return sent;
    }

    public void Snapshot(int total, int ack, List<int> active, bool final)
    {
        if (total < 0 || total > 100000 || ack < acknowledged || ack > sent) throw new FormatException();
        acknowledged = ack;
        Total = total;
        for (int i = claims.Count - 1; i >= 0; i--)
        {
            var claim = claims[i];
            if (!final && claim.sequence > ack && active.Contains(claim.id)) continue;
            Pending -= claim.value;
            claims.RemoveAt(i);
        }
    }

    public bool Settle(bool campaignVictory)
    {
        if (settled || !campaignVictory) return false;
        settled = true;
        return true;
    }
}
