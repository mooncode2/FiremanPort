using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FiremanDesktop
{
    internal static partial class Round
    {
        private static LanLink link;
        private static bool guest, inGame, awaitingPeer, levelReady, changingScene, ended, success;
        private static int id, world, level, oldMode, oldWorld, oldLevel;
        private static bool oldTwoPlayer;
        private static Page returnPage;
        private static FireMap custom;
        private static byte[] native, deferredState;
        private static float nextTick, lastRemoteInput, peerDeadline;
        private static int remoteKeys;
        private static bool localCampaignPause;
        private static int lives;
        private static GameManager scene;

        internal static bool IsGuest { get { return guest && IsNetwork; } }
        internal static bool IsNetwork { get { return link != null; } }
        internal static bool Connected { get { return link != null && link.Connected; } }
        internal static bool InGame { get { return inGame; } }
        internal static bool GuestWorld { get { return IsGuest && InGame; } }
        internal static bool Success { get { return success; } }
        internal static int TotalVictims { get { return inGame && levelReady ? Victim.cptDudes : 0; } }
        internal static int Rescued
        {
            get
            {
                return scene == null ? 0 : (scene.savedDudeA ? 1 : 0) + (scene.savedDudeB ? 1 : 0) +
                    (scene.savedDudeC ? 1 : 0);
            }
        }
        internal static string Title
        {
            get
            {
                if (custom != null) return custom.Name;
                VarsManager vars = VarsManager.Instance;
                return DeskUi.T("Level ", "Уровень ") + vars.worldToLoad + "–" + vars.levelToLoad;
            }
        }

        internal static bool Host(int port)
        {
            var transport = new LanLink();
            try { transport.Host(port); }
            catch (IOException) { transport.End(null); return false; }
            guest = false;
            link = transport;
            return true;
        }

        internal static void Join(string address, int port)
        {
            guest = true;
            link = new LanLink();
            link.Join(address, port);
        }

        internal static void Disconnect()
        {
            if (link == null) return;
            link.End(null);
            link = null;
            guest = false;
        }

        internal static void Test(FireMap map, Page back)
        {
            returnPage = back;
            Start(map.Theme, 1, map);
        }

        internal static void HostStart(int chosenWorld, int chosenLevel, FireMap map)
        {
            if (!Connected || guest) return;
            using (MemoryStream output = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(output))
            {
                id = id == int.MaxValue ? 1 : id + 1;
                writer.Write(id);
                writer.Write((byte)chosenWorld);
                writer.Write((byte)chosenLevel);
                byte[] bytes = map == null ? new byte[0] : map.Serialize();
                writer.Write(bytes.Length);
                writer.Write(bytes);
                link.Send(LanLink.Start, output.ToArray());
            }
            returnPage = Page.Lan;
            Start(chosenWorld, chosenLevel, map);
        }

        private static void Start(int selectedWorld, int selectedLevel, FireMap map)
        {
            VarsManager vars = VarsManager.Instance;
            if (!inGame)
            {
                oldMode = VarsManager.GameMode;
                oldTwoPlayer = vars.twoPlayer;
                oldWorld = vars.worldToLoad;
                oldLevel = vars.levelToLoad;
            }
            world = selectedWorld;
            level = selectedLevel;
            // Keeping a dedicated native payload allows the editor's draft to survive the test.
            custom = map;
            native = map == null ? null : map.NativeLevel();
            inGame = true;
            changingScene = true;
            levelReady = ended = success = false;
            awaitingPeer = IsNetwork && !IsGuest;
            peerDeadline = Time.realtimeSinceStartup + 20f;
            scene = null;
            deferredState = null;
            remoteKeys = 0;
            nextTick = 0;
            VarsManager.setGameModeTemporally(1);
            vars.twoPlayer = IsNetwork;
            vars.worldToLoad = world;
            vars.levelToLoad = level;
            vars.goToLevelSelector = vars.goToShop = false;
            vars.returnToGame = vars.loadMenu = false;
            vars.loadGame = true;
            DeskUi.Instance.Open(Page.None);
            SceneManager.LoadScene("SceneLoading");
        }

        internal static byte[] Bytes(TextAsset asset)
        {
            return native ?? (asset == null ? null : asset.bytes);
        }

        internal static void LevelStarted(GameManager manager)
        {
            if (!inGame) return;
            scene = manager;
            changingScene = false;
            levelReady = true;
            lives = 3;
            scene.life = lives;
            scene.updateLifeUI();
            RegisterWorld();
            if (IsGuest)
            {
                link.Send(LanLink.Ready, WriteId());
                if (deferredState != null) ApplyState(deferredState);
                deferredState = null;
            }
            else if (awaitingPeer)
            {
                scene.Status = GameManager.PAUSED;
                scene.panelPause.gameObject.SetActive(false);
            }
        }

        private static byte[] WriteId()
        {
            using (MemoryStream stream = new MemoryStream(4))
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(id);
                return stream.ToArray();
            }
        }

        internal static bool Pause(GameManager manager)
        {
            if (manager == null || DeskUi.Instance == null) return false;
            if (changingScene || ended || awaitingPeer) return true;
            if (DeskUi.Instance.Current == Page.Pause)
            {
                Resume();
                DeskUi.Instance.Open(Page.None);
                return true;
            }
            if (DeskUi.Instance.Blocking) return true;
            if (manager.Status != GameManager.RUNNING && manager.Status != GameManager.PAUSED) return false;
            localCampaignPause = !IsNetwork;
            if (localCampaignPause)
            {
                manager.Status = GameManager.PAUSED;
                manager.panelPause.gameObject.SetActive(false);
                if (inGame) UnityEngine.AudioPlayerEx.pauseMusic(.1f);
            }
            DeskUi.Instance.Open(Page.Pause);
            return true;
        }

        internal static void Resume()
        {
            if (!localCampaignPause) return;
            localCampaignPause = false;
            GameManager manager = GameManager.Instance;
            if (manager == null) return;
            manager.Status = GameManager.RUNNING;
            if (inGame) UnityEngine.AudioPlayerEx.resumeMusic(.1f);
        }

        internal static void Finish(bool cleared)
        {
            if (ended || IsGuest || scene == null) return;
            End(cleared);
        }

        private static void End(bool cleared)
        {
            ended = true;
            success = cleared;
            scene.Status = GameManager.PAUSED;
            scene.panelPause.gameObject.SetActive(false);
            scene.panelGameUI.gameObject.SetActive(false);
            if (cleared) Sounds.snd_ig_goodjob.Play();
            DeskUi.Instance.Open(Page.Result);
        }

        internal static void Death(GameManager manager, Pompier player)
        {
            if (!inGame) { manager.restart(); return; }
            if (ended || IsGuest) return;
            lives = Mathf.Max(0, lives - 1);
            scene.life = lives;
            scene.updateLifeUI();
            if (lives == 0) End(false);
            else player.returnToBorne();
        }

        internal static void Retry()
        {
            localCampaignPause = false;
            if (!inGame)
            {
                DeskUi.Instance.Open(Page.None);
                GameManager.Instance.btnRetry();
                return;
            }
            if (IsNetwork) HostStart(world, level, custom);
            else Start(world, level, custom);
        }

        internal static void Return()
        {
            localCampaignPause = false;
            if (!inGame)
            {
                DeskUi.Instance.Open(Page.None);
                GameManager.Instance.btnHome();
                return;
            }
            if (IsNetwork && !IsGuest) link.Send(LanLink.Lobby, WriteId());
            else if (IsGuest)
            {
                Disconnect();
                returnPage = Page.Lan;
            }
            GoToMenu();
        }

        private static void GoToMenu()
        {
            inGame = levelReady = ended = awaitingPeer = false;
            remoteKeys = 0;
            native = null;
            custom = null;
            localCampaignPause = false;
            scene = null;
            worldActors.Clear();
            worldIndex.Clear();
            VarsManager vars = VarsManager.Instance;
            VarsManager.setGameModeTemporally(oldMode);
            vars.twoPlayer = oldTwoPlayer;
            vars.worldToLoad = oldWorld;
            vars.levelToLoad = oldLevel;
            vars.goToLevelSelector = vars.goToShop = false;
            vars.loadGame = vars.returnToGame = false;
            vars.loadMenu = true;
            changingScene = true;
            DeskUi.Instance.Open(Page.None);
            SceneManager.LoadScene("SceneLoading");
        }

        internal static bool RemoteHeld(int action)
        {
            return (remoteKeys & (1 << action)) != 0 && Time.realtimeSinceStartup - lastRemoteInput < .4f;
        }

        internal static bool FreezeInput { get { return awaitingPeer || ended; } }

        internal static void Update()
        {
            if (!inGame && changingScene && MenusManager.Instance != null &&
                SceneManager.GetActiveScene().name == "SceneMenus")
            {
                changingScene = false;
                if (returnPage == Page.Editor) DeskUi.Instance.ReturnEditor();
                else if (returnPage == Page.Library) DeskUi.Instance.OpenLibrary(false);
                else DeskUi.Instance.Open(returnPage);
            }
            if (link == null) return;
            if (link.Failure != null || (awaitingPeer && Time.realtimeSinceStartup > peerDeadline))
            {
                ConnectionLost();
                return;
            }

            try
            {
                LanLink.Packet packet;
                for (int i = 0; i < 26 && (packet = link.Read()) != null; i++)
                    Receive(packet);
            }
            catch (IOException) { ProtocolError(); }
            catch (ArgumentException) { ProtocolError(); }
        }

        private static void ProtocolError()
        {
            if (link != null) link.End("version");
        }

        private static void ConnectionLost()
        {
            bool badProtocol = link.Failure == "version";
            Disconnect();
            if (inGame)
            {
                returnPage = Page.Lan;
                GoToMenu();
            }
            DeskUi.Instance.Notify(badProtocol ? DeskUi.T("Incompatible Fireman connection.", "Несовместимая версия Fireman.") :
                DeskUi.T("Connection closed.", "Соединение закрыто."));
        }

        private static void Receive(LanLink.Packet packet)
        {
            if (!guest && (packet.Kind == LanLink.Start || packet.Kind == LanLink.State || packet.Kind == LanLink.Lobby))
                throw new InvalidDataException();
            if (guest && (packet.Kind == LanLink.Input || packet.Kind == LanLink.Ready))
                throw new InvalidDataException();
            using (MemoryStream stream = new MemoryStream(packet.Body))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                int packetId = reader.ReadInt32();
                if (packet.Kind == LanLink.Start)
                {
                    int w = reader.ReadByte(), l = reader.ReadByte(), size = reader.ReadInt32();
                    if (w < 1 || w > 3 || l < 1 || l > 18 || size < 0 || size > FireMap.MaxFile ||
                        size != stream.Length - stream.Position) throw new InvalidDataException();
                    FireMap map = size == 0 ? null : FireMap.Read(FireMap.ReadBytes(reader, size));
                    if (map != null && (map.Theme != w || map.Validate() != null)) throw new InvalidDataException();
                    id = packetId;
                    returnPage = Page.Lan;
                    Start(w, l, map);
                    return;
                }
                if (!inGame || packetId != id) return;
                if (packet.Kind == LanLink.State)
                {
                    if (!levelReady) deferredState = packet.Body;
                    else ApplyState(packet.Body);
                    return;
                }
                if (packet.Kind == LanLink.Input)
                {
                    remoteKeys = reader.ReadByte() & 63;
                    lastRemoteInput = Time.realtimeSinceStartup;
                }
                if (stream.Position != stream.Length) throw new InvalidDataException();
                if (packet.Kind == LanLink.Ready)
                {
                    if (awaitingPeer && levelReady)
                    {
                        scene.Status = GameManager.RUNNING;
                        awaitingPeer = false;
                    }
                    else awaitingPeer = false;
                }
                if (packet.Kind == LanLink.Lobby) GoToMenu();
            }
        }

        internal static void LateUpdate()
        {
            if (!inGame || !levelReady || scene == null) return;
            if (IsGuest) PresentPlayers();
            else if (!ended && !awaitingPeer)
            {
                // Custom maps can contain open drops. The original levels use their own hazard layout.
                if (IsNetwork) MovePlatformRider();
                if (custom != null)
                    for (int i = 0; i < GameManager.pompiers.Count; i++)
                    {
                        Pompier p = GameManager.pompiers[i];
                        Vector3 pos = p.transform.localPosition;
                        if (pos.y < LevelLoader.scaleY(FireMap.MinY + FireMap.Height + 1) ||
                            pos.x < LevelLoader.scaleX(FireMap.MinX - 2) ||
                            pos.x > LevelLoader.scaleX(FireMap.MinX + FireMap.Width + 1))
                            p.laMort();
                    }
            }
            if (!Connected || Time.realtimeSinceStartup < nextTick) return;
            nextTick = Time.realtimeSinceStartup + .045f;
            if (IsGuest)
            {
                using (MemoryStream stream = new MemoryStream(5))
                using (BinaryWriter writer = new BinaryWriter(stream))
                {
                    int keys = 0;
                    if (!DeskUi.Instance.Blocking)
                        for (int i = 0; i < 6; i++) if (DeskUi.Held(i)) keys |= 1 << i;
                    writer.Write(id);
                    writer.Write((byte)keys);
                    link.Send(LanLink.Input, stream.ToArray());
                }
            }
            else if (!awaitingPeer)
                link.Send(LanLink.State, CaptureState());
        }
    }
}
