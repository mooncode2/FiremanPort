using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FiremanDesktop
{
    internal static partial class Round
    {
        private const int MaximumActors = 4096, MaximumEffects = 300;
        private sealed class Actor
        {
            internal Transform Root;
            internal byte Kind;
            internal Fire Fire;
            internal Victim Victim;
            internal BaseSpawnable Pickup;
            internal SkeletonAnimation Spine;
            internal UISprite Sprite;
        }

        private struct Pose
        {
            internal Vector3 Body, Art;
            internal float Direction, Aim, Water;
            internal byte Animation;
            internal bool Visible, Spraying;
        }

        private static readonly string[] PlayerAnimations = { "Idle", "Run", "Jump", "Land", "Jetpack" };
        private static readonly Pose[] poses = new Pose[2];
        private static readonly float[] water = new float[2];
        private static readonly bool[] playerDead = new bool[2], spraying = new bool[2];
        private static bool havePose, guestSpraying;
        private static UpDown guestPlatform;
        private static Vector3 platformPosition;
        private static readonly List<Actor> worldActors = new List<Actor>();
        private static readonly HashSet<Transform> worldIndex = new HashSet<Transform>();
        private static readonly List<Transform> effects = new List<Transform>();
        private static readonly List<Transform>[] replicas = {new List<Transform>(), new List<Transform>(),
            new List<Transform>(), new List<Transform>(), new List<Transform>(), new List<Transform>()};

        private static void RegisterWorld()
        {
            worldActors.Clear();
            worldIndex.Clear();
            effects.Clear();
            guestPlatform = null;
            foreach (List<Transform> list in replicas) list.Clear();
            havePose = guestSpraying = false;
            for (int i = 0; i < 2; i++)
            {
                water[i] = 1;
                playerDead[i] = spraying[i] = false;
            }
            if (!IsNetwork) return;
            Transform root = scene.panelGame.transform;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                Actor actor = GetActor(child);
                if (actor == null) continue;
                worldActors.Add(actor);
                worldIndex.Add(child);
            }
            if (GameManager.pompiers.Count == 2)
                Physics.IgnoreCollision(GameManager.pompiers[0].mainCollider, GameManager.pompiers[1].mainCollider);
            if (!IsGuest) return;
            foreach (Rigidbody body in root.GetComponentsInChildren<Rigidbody>(true))
            {
                body.isKinematic = true;
                body.detectCollisions = false;
            }
        }

        private static Actor GetActor(Transform t)
        {
            byte kind;
            Fire fire = t.GetComponent<Fire>();
            Victim victim = t.GetComponent<Victim>();
            BaseSpawnable pickup = null;
            if (fire != null) kind = 1;
            else if (victim != null) kind = 2;
            else if (t.GetComponent<BaseEntity>() != null) kind = 3;
            else if ((pickup = t.GetComponent<Coin>()) != null) kind = 4;
            else if ((pickup = t.GetComponent<Tank>()) != null) kind = 5;
            else if (t.GetComponent<UpDown>() != null) kind = 6;
            else if (t.GetComponent<BlocSwitch>() != null) kind = 7;
            else if (t.GetComponent<ObjetCache>() != null) kind = 8;
            else if (t.GetComponent<Truc>() != null) kind = 9;
            else return null;
            SkeletonAnimation spine = t.GetComponentInChildren<SkeletonAnimation>(true);
            UISprite sprite = t.GetComponentInChildren<UISprite>(true);
            return new Actor { Root = t, Kind = kind, Fire = fire, Victim = victim,
                Pickup = pickup, Spine = spine, Sprite = sprite };
        }

        internal static void PlayerTelemetry(Pompier player, float amount, bool dead, bool usingWater)
        {
            if (!IsNetwork || player.playerIndex < 0 || player.playerIndex > 1) return;
            int i = player.playerIndex;
            water[i] = amount;
            playerDead[i] = dead;
            spraying[i] = usingWater;
            if (!IsGuest && scene != null && i == 1)
                scene.waterBarre.fillAmount = Mathf.Clamp01(water[0]) * .76f + .12f;
        }

        internal static void PlatformForGuest(UpDown current, UpDown collisions)
        {
            if (current == null && guestPlatform != collisions) return;
            if (current == guestPlatform) return;
            guestPlatform = current;
            if (current != null) platformPosition = current.transform.localPosition;
        }

        private static void MovePlatformRider()
        {
            if (guestPlatform == null || GameManager.pompiers.Count != 2 || ended) return;
            Vector3 position = guestPlatform.transform.localPosition;
            Pompier player = GameManager.pompiers[1];
            Vector3 delta = position - platformPosition;
            player.transform.localPosition += delta;
            platformPosition = position;
        }

        internal static Pompier Closest(GameManager manager, Component subject)
        {
            if (!IsNetwork || !inGame || GameManager.pompiers.Count != 2) return manager.Player1;
            Pompier a = GameManager.pompiers[0], b = GameManager.pompiers[1];
            if (playerDead[1]) return a;
            if (playerDead[0]) return b;
            Vector3 pos = subject.transform.position;
            Vector2 first = a.transform.position - pos, second = b.transform.position - pos;
            return first.sqrMagnitude <= second.sqrMagnitude ? a : b;
        }

        internal static Vector3 CameraFor(Vector3 actual, Component subject)
        {
            if (!IsNetwork || !inGame || IsGuest || GameManager.pompiers == null ||
                GameManager.pompiers.Count != 2) return actual;
            Vector2 diff = subject.transform.position - actual;
            if (Mathf.Abs(diff.x) <= GameManager.tailleZoneX && Mathf.Abs(diff.y) <= GameManager.tailleZoneY)
                return actual;
            Vector3 remote = GameManager.pompiers[1].transform.position;
            remote.z = actual.z;
            return remote;
        }

        private static byte[] CaptureState()
        {
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(id);
                writer.Write((byte)(ended ? success ? 2 : 3 : 1));
                writer.Write((byte)lives);
                writer.Write((byte)((scene.savedDudeA ? 1 : 0) | (scene.savedDudeB ? 2 : 0) |
                    (scene.savedDudeC ? 4 : 0)));
                for (int i = 0; i < 2; i++)
                {
                    Pompier player = GameManager.pompiers[i];
                    SkeletonAnimation spine = player.mAnim2.GetComponent<SkeletonAnimation>();
                    string animation = AnimationName(spine);
                    WritePosition(writer, player.transform.localPosition);
                    WritePosition(writer, player.mAnim2.transform.localPosition);
                    writer.Write(player.shotDir.x < 0);
                    writer.Write((byte)Mathf.RoundToInt(Mathf.Clamp01(player.shotDir.y) * 255));
                    writer.Write((byte)Mathf.RoundToInt(Mathf.Clamp01(water[i]) * 255));
                    writer.Write((byte)Mathf.Max(0, Array.IndexOf(PlayerAnimations, animation)));
                    writer.Write(player.mAnim2.GetComponent<Renderer>().enabled);
                    writer.Write(spraying[i] && !ended);
                }
                writer.Write((ushort)worldActors.Count);
                foreach (Actor actor in worldActors)
                {
                    Transform root = actor.Root;
                    bool exists = root != null && (actor.Pickup == null || !actor.Pickup.Deleted);
                    writer.Write((byte)(actor.Kind | (exists ? 16 : 0)));
                    if (!exists) continue;
                    if (actor.Fire != null) writer.Write(actor.Fire.isAshes);
                    else if (actor.Victim != null) writer.Write((byte)Mathf.RoundToInt(Mathf.Clamp01(actor.Victim.scale) * 255));
                    else if (actor.Spine != null)
                    {
                        WritePosition(writer, root.localPosition);
                        writer.Write(actor.Spine.transform.localScale.x < 0);
                        writer.Write(actor.Spine.GetComponent<Renderer>().enabled);
                        writer.Write(AnimationName(actor.Spine));
                    }
                    else if (actor.Kind == 6 || actor.Kind == 7)
                    {
                        WritePosition(writer, root.localPosition);
                        writer.Write(actor.Sprite == null ? "" : actor.Sprite.spriteName);
                    }
                }
                WriteEffects(writer);
                return stream.ToArray();
            }
        }

        private static string AnimationName(SkeletonAnimation spine)
        {
            return spine != null && spine.state != null && spine.state.Animation != null ?
                spine.state.Animation.Name : "";
        }

        private static void WritePosition(BinaryWriter writer, Vector3 pos)
        {
            writer.Write(pos.x);
            writer.Write(pos.y);
            writer.Write(pos.z);
        }

        private static Vector3 ReadPosition(BinaryReader reader)
        {
            Vector3 position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            if (!(Mathf.Abs(position.x) < 30000 && Mathf.Abs(position.y) < 30000 && Mathf.Abs(position.z) < 30000))
                throw new InvalidDataException();
            return position;
        }

        private static void ApplyState(byte[] bytes)
        {
            using (MemoryStream stream = new MemoryStream(bytes))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                if (reader.ReadInt32() != id) return;
                int status = reader.ReadByte();
                int life = reader.ReadByte();
                int rescue = reader.ReadByte();
                if (status < 1 || status > 3 || life > 3 || rescue > 7) throw new InvalidDataException();
                for (int i = 0; i < 2; i++)
                {
                    var pose = new Pose { Body = ReadPosition(reader), Art = ReadPosition(reader),
                        Direction = reader.ReadBoolean() ? -1 : 1, Aim = reader.ReadByte() / 255f,
                        Water = reader.ReadByte() / 255f, Animation = reader.ReadByte(), Visible = reader.ReadBoolean(),
                        Spraying = reader.ReadBoolean() };
                    if (pose.Animation >= PlayerAnimations.Length) throw new InvalidDataException();
                    poses[i] = pose;
                }
                int count = reader.ReadUInt16();
                if (count != worldActors.Count || count > MaximumActors) throw new InvalidDataException();
                for (int i = 0; i < count; i++) ApplyActor(reader, worldActors[i]);
                ReadEffects(reader);
                if (stream.Position != stream.Length) throw new InvalidDataException();
                if (!havePose)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        Pompier player = GameManager.pompiers[i];
                        player.transform.localPosition = poses[i].Body;
                        player.mAnim2.transform.localPosition = poses[i].Art;
                    }
                    Camera camera = GameManager.mainCamera;
                    Vector3 start = GameManager.pompiers[1].transform.position;
                    camera.transform.position = new Vector3(start.x, start.y, camera.transform.position.z);
                }
                havePose = true;
                if (scene.life != life) { scene.life = life; scene.updateLifeUI(); }
                if (RescuedFlags() != rescue)
                {
                    scene.savedDudeA = (rescue & 1) != 0;
                    scene.savedDudeB = (rescue & 2) != 0;
                    scene.savedDudeC = (rescue & 4) != 0;
                    scene.updateDudesUI();
                    Sounds.snd_ig_survivor.Play();
                }
                if (status > 1 && !ended) End(status == 2);
            }
        }

        private static int RescuedFlags()
        {
            return (scene.savedDudeA ? 1 : 0) | (scene.savedDudeB ? 2 : 0) | (scene.savedDudeC ? 4 : 0);
        }

        private static void ApplyActor(BinaryReader reader, Actor actor)
        {
            byte state = reader.ReadByte();
            if ((state & 15) != actor.Kind || state > 31) throw new InvalidDataException();
            bool alive = (state & 16) != 0;
            if (actor.Root == null) throw new InvalidDataException();
            if (actor.Root.gameObject.activeSelf != alive) actor.Root.gameObject.SetActive(alive);
            if (!alive) return;
            if (actor.Fire != null)
            {
                bool ash = reader.ReadBoolean();
                if (actor.Fire.GetComponent<Renderer>() != null && actor.Fire.isAshes != ash)
                {
                    if (ash) actor.Fire.SetAsh();
                    else actor.Fire.SetFire();
                }
            }
            else if (actor.Victim != null)
            {
                float scale = reader.ReadByte() / 255f;
                float scaleXY = actor.Victim.initScale * scale;
                actor.Victim.sprite.transform.localScale = new Vector3(scaleXY, scaleXY, 1f);
                actor.Victim.spriteFleche.enabled = scale > .99f;
            }
            else if (actor.Spine != null)
            {
                actor.Root.localPosition = ReadPosition(reader);
                Vector3 scale = actor.Spine.transform.localScale;
                scale.x = Mathf.Abs(scale.x) * (reader.ReadBoolean() ? -1 : 1);
                actor.Spine.transform.localScale = scale;
                // Host culling may hide distant models. Both cameras can view the authoritative position.
                bool visible = reader.ReadBoolean();
                if (!visible)
                {
                    Vector2 separation = actor.Root.position - GameManager.pompiers[1].transform.position;
                    visible = Mathf.Abs(separation.x) <= GameManager.tailleZoneX &&
                        Mathf.Abs(separation.y) <= GameManager.tailleZoneY;
                }
                actor.Spine.GetComponent<Renderer>().enabled = visible;
                SetAnimation(actor.Spine, reader.ReadString());
            }
            else if (actor.Kind == 6 || actor.Kind == 7)
            {
                actor.Root.localPosition = ReadPosition(reader);
                string sprite = reader.ReadString();
                if (actor.Sprite != null && actor.Sprite.atlas != null && actor.Sprite.atlas.GetSprite(sprite) != null)
                    actor.Sprite.spriteName = sprite;
            }
        }

        private static void SetAnimation(SkeletonAnimation spine, string animation)
        {
            if (animation.Length <= 48 && animation.Length != 0 && spine.state != null &&
                animation != AnimationName(spine) && spine.skeleton.Data.FindAnimation(animation) != null)
                spine.state.SetAnimation(animation, true);
        }

        private static void PresentPlayers()
        {
            if (!havePose) return;
            for (int i = 0; i < 2; i++)
            {
                Pompier player = GameManager.pompiers[i];
                Pose pose = poses[i];
                player.transform.localPosition = Smooth(player.transform.localPosition, pose.Body);
                player.mAnim2.transform.localPosition = Smooth(player.mAnim2.transform.localPosition, pose.Art);
                player.mAnim2.transform.localScale = new Vector3(pose.Direction, 1, 1);
                player.mAnim2.GetComponent<Renderer>().enabled = pose.Visible;
                SkeletonAnimation spine = player.mAnim2.GetComponent<SkeletonAnimation>();
                SetAnimation(spine, PlayerAnimations[pose.Animation]);
                spine.skeleton.FindBone("Blaster").Data.Rotation = 18f * pose.Aim;
                spine.skeleton.UpdateWorldTransform();
            }
            Transform camera = GameManager.mainCamera.transform;
            Vector3 pos = GameManager.pompiers[1].transform.position;
            Vector3 target = new Vector3(pos.x + .33f * poses[1].Direction, pos.y, camera.position.z);
            camera.position = Vector3.Lerp(camera.position, target, 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime));
            scene.waterBarre.fillAmount = poses[1].Water * .76f + .12f;
            bool spray = poses[0].Spraying || poses[1].Spraying;
            if (spray != guestSpraying)
            {
                guestSpraying = spray;
                if (spray) Sounds.snd_fireman_shoot_loop.Play();
                else Sounds.snd_fireman_shoot_loop.Stop();
            }
        }

        private static Vector3 Smooth(Vector3 before, Vector3 after)
        {
            return (before-after).sqrMagnitude > 4900 ? after :
                Vector3.Lerp(before, after, 1f - Mathf.Exp(-34f * Time.unscaledDeltaTime));
        }

        private static byte EffectKind(Transform effect)
        {
            BaseSpawnable item = effect.GetComponent<BaseSpawnable>();
            if (item != null && item.Deleted) return 255;
            if (item is Goutte) return 0;
            if (item is Coin) return 1;
            if (item is Tank) return 2;
            if (item is Projectile) return 3;
            if (effect.GetComponent<Projectile2>() != null) return 4;
            if (effect.GetComponent<Fire>() != null) return 5;
            return 255;
        }

        private static void WriteEffects(BinaryWriter writer)
        {
            effects.Clear();
            Transform root = scene.panelGame.transform;
            for (int i = 0; i < root.childCount && effects.Count < MaximumEffects; i++)
            {
                Transform child = root.GetChild(i);
                if (child.gameObject.activeSelf && !worldIndex.Contains(child) && EffectKind(child) < 6)
                    effects.Add(child);
            }
            writer.Write((ushort)effects.Count);
            foreach (Transform effect in effects)
            {
                byte kind = EffectKind(effect);
                writer.Write(kind);
                WritePosition(writer, effect.localPosition);
                writer.Write(Mathf.Repeat(effect.localEulerAngles.z, 360));
                writer.Write(kind == 0 ? effect.localScale.x : 1f);
            }
        }

        private static void ReadEffects(BinaryReader reader)
        {
            int count = reader.ReadUInt16();
            if (count > MaximumEffects) throw new InvalidDataException();
            int[] used = new int[replicas.Length];
            for (int i = 0; i < count; i++)
            {
                int kind = reader.ReadByte();
                Vector3 pos = ReadPosition(reader);
                float angle = reader.ReadSingle(), scale = reader.ReadSingle();
                if (kind >= used.Length || !(angle >= 0 && angle < 361) || !(scale > 0 && scale <= 3))
                    throw new InvalidDataException();
                List<Transform> list = replicas[kind];
                int offset = used[kind]++;
                if (offset == list.Count) list.Add(CreateEffect(kind, pos));
                Transform effect = list[offset];
                effect.gameObject.SetActive(true);
                effect.localPosition = pos;
                effect.localRotation = Quaternion.Euler(0, 0, angle);
                effect.localScale = new Vector3(scale, scale, 1);
            }
            for (int k = 0; k < used.Length; k++)
                for (int i = used[k]; i < replicas[k].Count; i++)
                    if (replicas[k][i].gameObject.activeSelf) replicas[k][i].gameObject.SetActive(false);
        }

        private static Transform CreateEffect(int kind, Vector3 pos)
        {
            if (kind == 4) return LevelLoader.add_Projectile2(pos, Vector3.zero).transform;
            if (kind == 5)
            {
                Transform flame = Fire.create().transform;
                flame.parent = scene.panelGame.transform;
                flame.localPosition = pos;
                return flame;
            }
            GameObject prefab = kind == 0 ? scene.prefabGoutte : kind == 1 ? scene.prefabCoin :
                kind == 2 ? scene.prefabTank : scene.prefabProjectile;
            GameObject copy = Object.Instantiate(prefab);
            Transform t = copy.transform;
            t.parent = scene.panelGame.transform;
            t.localPosition = pos;
            if (kind == 0) copy.GetComponent<Goutte>().setGoutte(pos, Vector2.right, 1f);
            Rigidbody body = copy.GetComponent<Rigidbody>();
            if (body != null) { body.isKinematic = true; body.detectCollisions = false; }
            return t;
        }
    }
}
