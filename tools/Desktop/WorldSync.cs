using static DesktopText;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public sealed partial class FiremanDesktop
{
    // Scene objects keep their loading order. Projectiles and new fires have
    // shorter lifetimes and are replicated separately by spawn type.
    readonly List<Component> worldEffects = new List<Component>();
    readonly List<Motion> effectTracks = new List<Motion>();
    readonly List<Component> replicas = new List<Component>();
    readonly List<FieldInfo> health = new List<FieldInfo>();
    readonly List<SkeletonAnimation> animations = new List<SkeletonAnimation>();
    readonly Dictionary<BlocSwitch, float> previewSwitches = new Dictionary<BlocSwitch, float>();
    readonly List<ObjetCache> relics = new List<ObjetCache>();
    static readonly string[] motions = { "", "walk", "hurt", "ecraser", "walk-eteint", "shoot", "fall", "idle", "die", "attack" };
    int originalRelics, sharedRelics;
    bool applyingDeath, grantingRelic;
    public static bool BlockLocalDeath() => GuestWorld() && !app.applyingDeath;

    public static void TrackEffect(Component effect)
    {
        if (!Networked() || !app.playing || app.loading || app.Guest) return;
        if (!app.worldEffects.Contains(effect)) app.worldEffects.Add(effect);
    }

    void ResetWorld()
    {
        tracks.Clear();
        previewSwitches.Clear();
        flashUntil.Clear();
        health.Clear();
        animations.Clear();
        actors.Clear();
        worldEffects.Clear();
        replicas.Clear();
        effectTracks.Clear();
        relics.Clear();
        originalRelics = sharedRelics = 0;
    }

    void AddActor(Component actor)
    {
        actors.Add(actor);
        var enemy = actor as BaseEntity;
        var field = enemy == null || enemy is Victim || enemy is Ennemi1 ? null :
            enemy.GetType().GetField("life", BindingFlags.NonPublic | BindingFlags.Instance);
        health.Add(field);
        tracks.Add(Guest && (actor is UpDown || field != null) ? new Motion() : null);
        flashUntil.Add(0);
        animations.Add(field == null ? null : actor.GetComponentInChildren<SkeletonAnimation>());
        if (Guest && enemy != null)
        {
            var body = actor.GetComponent<Rigidbody>();
            if (body != null) body.isKinematic = true;
        }
    }

    void WriteWorld(BinaryWriter w)
    {
        int visible = 0;
        foreach (var item in relics) if (item != null) visible |= 1 << item.idObjet;
        w.Write(visible);
        w.Write(originalRelics & ~visible);
        w.Write(actors.Count);
        for (int i = 0; i < actors.Count; i++)
        {
            var actor = actors[i];
            if (actor == null || !actor.gameObject.activeSelf) { w.Write((byte)0); continue; }
            var fire = actor as Ennemi1;
            var button = actor as BlocSwitch;
            byte kind = (byte)(fire != null ? 2 : button != null ? 3 : health[i] != null ? 4 : 1);
            w.Write(kind);
            Position(w, actor);
            if (kind == 2) w.Write(fire.life);
            if (kind == 3) { w.Write(button.switched); w.Write(button.remainTime); }
            if (kind == 4)
            {
                w.Write((float)health[i].GetValue(actor));
                var anim = animations[i];
                int motion = anim == null || anim.state == null || anim.state.Animation == null ?
                    0 : Array.IndexOf(motions, anim.state.Animation.Name);
                w.Write((byte)Math.Max(0, motion));
                w.Write(anim != null && anim.transform.localScale.x < 0);
            }
        }
        for (int i = worldEffects.Count - 1; i >= 0; i--)
            if (worldEffects[i] == null || !worldEffects[i].gameObject.activeSelf) worldEffects.RemoveAt(i);
        w.Write(worldEffects.Count);
        foreach (var effect in worldEffects)
        {
            var fire = effect as Fire;
            w.Write((byte)(fire != null ? 1 : effect is Projectile ? 2 : 3));
            w.Write(effect.GetInstanceID());
            Position(w, effect);
            w.Write(fire != null ? fire.isAshes ? 1f : 0f : effect.transform.localEulerAngles.z);
        }
    }

    static float ReadNumber(BinaryReader r)
    {
        float value = r.ReadSingle();
        if (!(Math.Abs(value) < 100000)) throw new FormatException();
        return value;
    }

    void ReadWorld(BinaryReader r)
    {
        int visible = r.ReadInt32(), collected = r.ReadInt32();
        foreach (var item in relics)
        {
            if (item == null) continue;
            int bit = 1 << item.idObjet;
            if ((visible & bit) == 0) item.gameObject.SetActive(false);
            if ((collected & bit) == 0 || (sharedRelics & bit) != 0) continue;
            sharedRelics |= bit;
            Sounds.snd_ig_hidden.Play();
            if (custom == null && item.idObjet >= 0 && item.idObjet < 5 && !Vars.getObjetCache(world, item.idObjet))
            {
                grantingRelic = true;
                try { Vars.setObjetCache(world, item.idObjet); }
                finally { grantingRelic = false; }
            }
        }
        int count = r.ReadInt32();
        if (count != actors.Count) throw new FormatException(L("Разные версии карты", "Map versions differ"));
        for (int i = 0; i < count; i++)
        {
            var actor = actors[i];
            byte kind = r.ReadByte();
            if (kind == 0)
            {
                if (actor != null && actor.gameObject.activeSelf)
                {
                    actor.gameObject.SetActive(false);
                    if (actor is BaseEntity && !(actor is Victim))
                        Instantiate(Game.prefabPoufAnim, actor.transform.position, Quaternion.identity);
                }
                continue;
            }
            if (kind > 4) throw new FormatException();
            var position = ReadPosition(r, actor);
            if (actor != null)
            {
                if (tracks[i] != null) tracks[i].Push(actor.transform, position, serverTime, firstState || hostPaused);
                else actor.transform.localPosition = position;
            }
            var victim = actor as Victim;
            if (victim != null && victim.gameObject.activeSelf &&
                (victim.typeDude == 0 ? Game.savedDudeA : victim.typeDude == 1 ? Game.savedDudeB : Game.savedDudeC))
            {
                Sounds.snd_ig_survivor.Play();
                Instantiate(Game.prefabFlashAnim, victim.transform.position, Quaternion.identity);
                victim.gameObject.SetActive(false);
            }
            if (kind == 2)
            {
                float life = ReadNumber(r);
                var fire = actor as Ennemi1;
                if (fire == null || fire.mAnim == null) continue;
                if (life <= 0 && fire.life > 0) fire.Ash(true);
                if (life > 0 && fire.life <= 0) fire.Fire(false);
                fire.life = life;
            }
            if (kind == 3)
            {
                bool active = r.ReadBoolean();
                float time = ReadNumber(r);
                var button = actor as BlocSwitch;
                if (button == null) continue;
                // A local footstep or water hit already opened this door.
                // Keep it open until the matching host update can arrive.
                if (button.switched && !active && !firstState && !hostPaused)
                {
                    float until;
                    if (!previewSwitches.TryGetValue(button, out until))
                        previewSwitches[button] = until = Now + 2 * transit + .06f;
                    if (Now < until) continue;
                }
                previewSwitches.Remove(button);
                if (button.switched != active)
                { if (active) button.SwitchON(); else button.SwitchOFF(); }
                button.remainTime = time;
            }
            if (kind == 4)
            {
                float life = ReadNumber(r);
                int motion = r.ReadByte();
                bool left = r.ReadBoolean();
                if (motion >= motions.Length) throw new FormatException();
                if (actor == null || health[i] == null) continue;
                health[i].SetValue(actor, life);
                var anim = animations[i];
                if (anim == null || anim.state == null) continue;
                var scale = anim.transform.localScale;
                scale.x = Mathf.Abs(scale.x) * (left ? -1 : 1);
                anim.transform.localScale = scale;
                if (motion != 0 && anim.state.Animation != null && anim.state.Animation.Name != motions[motion] &&
                    anim.skeleton.Data.FindAnimation(motions[motion]) != null)
                    anim.state.SetAnimation(motions[motion], true);
            }
        }
        ReadEffects(r);
    }

    static void ReleaseEffect(Component c)
    {
        if (c == null) return;
        if (c is Projectile) ((Projectile)c).Deleted = true;
        else Destroy(c.gameObject);
    }

    void ReadEffects(BinaryReader r)
    {
        int count = r.ReadInt32();
        if (count < 0 || count > 4096) throw new FormatException();
        while (replicas.Count > count)
        {
            int last = replicas.Count - 1;
            ReleaseEffect(replicas[last]);
            replicas.RemoveAt(last);
            effectTracks.RemoveAt(last);
        }
        for (int i = 0; i < count; i++)
        {
            int kind = r.ReadByte();
            if (kind < 1 || kind > 3) throw new FormatException();
            int identity = r.ReadInt32();
            if (i == replicas.Count) { replicas.Add(null); effectTracks.Add(new Motion()); }
            var c = replicas[i];
            if (c == null || (kind == 1 ? !(c is Fire) : kind == 2 ? !(c is Projectile) : !(c is Projectile2)))
            {
                ReleaseEffect(c);
                if (kind == 1) c = Fire.create();
                else if (kind == 2)
                {
                    GameManager.projectiles.Update();
                    c = GameManager.newProjectile(0, 0, 0, 0);
                }
                else c = LevelLoader.add_Projectile2(Vector3.zero, Vector3.zero);
                replicas[i] = c;
            }
            // An expired projectile shifts the indices of later ones. Never
            // interpolate a new projectile from a previous occupant's position.
            var pos = ReadPosition(r, c);
            var track = effectTracks[i];
            if (kind == 1) { c.transform.localPosition = pos; track.active = false; }
            else track.Push(c.transform, pos, serverTime, hostPaused || track.identity != identity);
            track.identity = identity;
            float angle = ReadNumber(r);
            if (kind != 1) c.transform.localRotation = Quaternion.Euler(0, 0, angle);
            else
            {
                var fire = c.GetComponent<Ennemi1>();
                if (fire.mAnim != null && fire.mAnim.isAshes != (angle > 0))
                { if (angle > 0) fire.Ash(false); else fire.Fire(false); }
            }
        }
    }
}
