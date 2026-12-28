using UnityEngine;

// The local player runs Unity physics immediately. Other moving objects use
// the last two server samples, with short bounded extrapolation between them.
public sealed partial class FiremanDesktop
{
    const float SendPeriod = 1f / 60f;
    float nextSend, transit, serverTime, roundTrip;
    int lastTimed;
    readonly float[] sentAt = new float[256];
    readonly Motion peer = new Motion();
    readonly System.Collections.Generic.List<Motion> tracks = new System.Collections.Generic.List<Motion>();

    sealed class Motion
    {
        Vector3 sample, velocity;
        float at, received;
        public bool active;
        public int identity;

        public void Push(Transform obj, Vector3 value, float clock, bool reset)
        {
            float elapsed = clock - at;
            Vector3 delta = value - sample;
            if (reset || !active || elapsed < 0 || elapsed > .3f || delta.sqrMagnitude > 10000)
            {
                obj.localPosition = value;
                velocity = Vector3.zero;
            }
            else if (elapsed > .001f)
            {
                var measured = delta / elapsed;
                if (measured.sqrMagnitude > 2000000) measured = Vector3.zero;
                velocity = Vector3.Lerp(velocity, measured, elapsed / (.030f + elapsed));
            }
            active = true;
            sample = value;
            at = clock;
            received = Now;
        }

        public void Render(Transform obj, float latency, bool physical)
        {
            float age = Mathf.Min(Now - received, .075f);
            float lead = Mathf.Min(age + latency, .095f);
            var target = sample + velocity * lead;
            var current = obj.localPosition;
            // Partner physics already advances between packets. Platforms and
            // enemies only move here, so advance them at their measured speed.
            if (!physical && age < .075f) current += velocity * Mathf.Min(Time.deltaTime, .04f);
            float rate = physical ? .045f : .028f;
            obj.localPosition = Vector3.Lerp(current, target, Time.deltaTime / (rate + Time.deltaTime));
        }
    }

    void SampleDelay(int sequence)
    {
        if (sequence <= lastTimed || prediction.Sent - sequence >= sentAt.Length) return;
        float seconds = (Now - sentAt[sequence & 255]) * .5f;
        if (seconds >= 0 && seconds <= 1)
        {
            roundTrip = Mathf.Lerp(roundTrip, seconds * 2, lastTimed == 0 ? 1 : .12f);
            transit = Mathf.Lerp(transit, Mathf.Min(.085f, seconds), lastTimed == 0 ? 1 : .12f);
            lastTimed = sequence;
        }
    }

    void RenderWorld()
    {
        if (!Guest || !playing || loading || waiting || hostPaused || page != Page.None || Game == null ||
            Game.Status != GameManager.RUNNING || Time.deltaTime <= 0) return;
        if (peer.active) peer.Render(GameManager.pompiers[0].transform, transit, true);
        for (int i = 0; i < effectTracks.Count; i++)
            if (effectTracks[i].active && replicas[i] != null)
                effectTracks[i].Render(replicas[i].transform, transit, false);
        for (int i = 0; i < tracks.Count; i++)
        {
            var actor = actors[i];
            if (actor == null || !actor.gameObject.activeSelf) continue;
            var track = tracks[i];
            if (track != null && track.active) track.Render(actor.transform, transit, false);
            if (flashUntil[i] > 0 && Now >= flashUntil[i])
            {
                flashUntil[i] = 0;
                if (animations[i] != null) animations[i].skeleton.G = animations[i].skeleton.B = 1;
            }
        }
    }

    readonly System.Collections.Generic.List<float> flashUntil = new System.Collections.Generic.List<float>();
    public static bool PreviewHit(BaseEntity target, Goutte drop)
    {
        if (!GuestWorld()) return false;
        // Visual feedback is local. Health, destruction and loot are host-only.
        if (drop == null || drop.hit) return true;
        drop.ruisselle();
        int i = app.actors.IndexOf(target);
        if (i >= 0 && app.animations[i] != null)
        {
            var skeleton = app.animations[i].skeleton;
            skeleton.G = skeleton.B = .55f;
            app.flashUntil[i] = Now + .08f;
        }
        return true;
    }
}
