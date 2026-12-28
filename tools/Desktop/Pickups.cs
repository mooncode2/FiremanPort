using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public sealed partial class FiremanDesktop
{
    sealed class Drop
    {
        public int id, value;
        public BaseSpawnable item;
        public Vector3 position;
        public bool ready;
        public float retry;
    }

    readonly List<Drop> drops = new List<Drop>();
    readonly List<int> activeDrops = new List<int>();
    readonly List<Drop> incoming = new List<Drop>();
    PickupLedger ledger;
    int nextDrop, claimAck;
    static readonly FieldInfo pickupDelay = typeof(Coin).GetField("timeCanTake", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly FieldInfo experience = typeof(GameManager).GetField("gameXp", BindingFlags.NonPublic | BindingFlags.Instance);
    public static bool GuestWorld() => Networked() && app.playing && app.Guest;

    void ResetDrops()
    {
        ledger = new PickupLedger();
        claimAck = nextDrop = 0;
        drops.Clear();
        incoming.Clear();
        activeDrops.Clear();
    }

    // Called by both native factories, including bonus drops created mid-round.
    public static void RegisterDrop(BaseSpawnable item, int value)
    {
        if (!Networked() || !app.playing || app.Guest) return;
        var coin = item as Coin;
        // LevelLoader sets this flag after allocation for map items only.
        if (coin != null) coin.isStatic = false;
        else ((Tank)item).isStatic = false;
        for (int i = app.drops.Count - 1; i >= 0; i--)
            if (app.drops[i].item == item) app.drops.RemoveAt(i);
        app.drops.Add(new Drop { id = ++app.nextDrop, item = item, value = coin == null ? 0 : value });
    }

    void WriteDrops(BinaryWriter w)
    {
        w.Write(claimAck);
        w.Write((int)experience.GetValue(Game));
        for (int i = drops.Count - 1; i >= 0; i--)
            if (drops[i].item == null || drops[i].item.Deleted) drops.RemoveAt(i);
        w.Write((byte)drops.Count);
        foreach (var d in drops)
        {
            w.Write(d.id);
            w.Write((byte)d.value);
            w.Write(d.value == 0 || (float)pickupDelay.GetValue(d.item) < 0);
            Position(w, d.item);
        }
    }

    void Claim(int sequence, int id)
    {
        if (sequence <= claimAck) return;
        if (sequence != claimAck + 1) throw new FormatException();
        claimAck = sequence;
        newInput = true;
        nextWorld = 0;
        if (loading || waiting || won || page != Page.None || Game.Status != GameManager.RUNNING) return;
        var guest = GameManager.pompiers[1];
        if ((bool)dead.GetValue(guest)) return;
        foreach (var d in drops)
        {
            if (d.id != id || d.item == null || d.item.Deleted) continue;
            var delta = guest.transform.localPosition - d.item.transform.localPosition;
            // One small margin for the difference between physics ticks.
            if (Mathf.Abs(delta.x) >= 55 || Mathf.Abs(delta.y) >= 55) return;
            if (d.value == 0)
            {
                if (guest.IsFullWater()) return;
                guest.refill(.5f);
                Sounds.snd_ig_checkpoint.Play();
            }
            else
            {
                if ((float)pickupDelay.GetValue(d.item) >= 0) return;
                Game.pieceOwned += d.value;
                Sounds.snd_ig_coin.Play();
            }
            d.item.Deleted = true;
            return;
        }
    }

    void PreviewDrops()
    {
        var player = GameManager.pompiers[1];
        if (waiting || hostPaused || page != Page.None || (bool)dead.GetValue(player)) return;
        foreach (var d in drops)
        {
            if (!d.ready || Now < d.retry || ledger.Has(d.id) || (d.value == 0 && player.IsFullWater())) continue;
            var delta = player.transform.localPosition - d.item.transform.localPosition;
            if (Mathf.Abs(delta.x) >= 40 || Mathf.Abs(delta.y) >= 40) continue;
            int seq = ledger.Request(d.id, d.value);
            if (seq == 0) continue;
            var packet = new byte[10];
            packet[0] = Collect;
            packet[1] = round;
            Buffer.BlockCopy(BitConverter.GetBytes(seq), 0, packet, 2, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(d.id), 0, packet, 6, 4);
            link.Send(packet);
            d.item.gameObject.SetActive(false);
            if (d.value == 0) { player.refill(.5f); Sounds.snd_ig_checkpoint.Play(); }
            else Sounds.snd_ig_coin.Play();
            Game.pieceOwned = ledger.Total + ledger.Pending;
        }
    }

    void ReadDrops(BinaryReader r, int total, int status)
    {
        int ack = r.ReadInt32(), xp = r.ReadInt32();
        int count = r.ReadByte(), coins = 0, tanks = 0;
        if (count > 100 || xp < 0 || xp > 1000000) throw new FormatException();
        activeDrops.Clear();
        incoming.Clear();
        int lastId = 0;
        for (int i = 0; i < count; i++)
        {
            int id = r.ReadInt32(), value = r.ReadByte();
            bool ready = r.ReadBoolean();
            if (id <= lastId || value > 2 || (value == 0 ? ++tanks : ++coins) > 50) throw new FormatException();
            lastId = id;
            activeDrops.Add(id);
            Drop d = null;
            foreach (var old in drops) if (old.id == id) { d = old; break; }
            if (d == null) d = new Drop { id = id, value = value };
            if (d.value != value) throw new FormatException();
            d.ready = ready;
            d.position = ReadPosition(r, null);
            incoming.Add(d);
        }
        int oldTotal = ledger.Total + ledger.Pending;
        ledger.Snapshot(total, ack, activeDrops, status >= 2);
        if (total > oldTotal && !firstState) Sounds.snd_ig_coin.Play();
        Game.pieceOwned = ledger.Total + ledger.Pending;
        foreach (var old in drops)
            if (!activeDrops.Contains(old.id)) old.item.Deleted = true;
        drops.Clear();
        GameManager.coins.Update();
        GameManager.tanks.Update();
        foreach (var d in incoming)
        {
            if (d.item == null)
            {
                if (d.value == 0) d.item = GameManager.newTank(0, 0, 0, 0, 1);
                else
                {
                    var coin = GameManager.newCoin(0, 0, 0, 0, d.value);
                    var body = coin.GetComponent<Rigidbody>();
                    body.useGravity = false;
                    body.velocity = Vector3.zero;
                    body.isKinematic = true;
                    d.item = coin;
                }
            }
            d.item.transform.localPosition = d.position;
            if (!ledger.Has(d.id) && !d.item.gameObject.activeSelf)
            {
                d.item.gameObject.SetActive(true);
                d.retry = Now + .2f;
            }
            drops.Add(d);
        }
        roundXp = xp;
    }
    int roundXp;
}
