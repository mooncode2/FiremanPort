using static DesktopText;
using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Keys = UnityEngine.Input;

public sealed partial class FiremanDesktop
{
    const byte StartLevel = 1, Return = 2, Snapshot = 3, Controls = 4, Heartbeat = 5, Loaded = 6, PauseRequest = 7, Collect = 8, PlayerFrame = 9;
    LanLink link;
    bool Guest => link != null && link.guest;
    int fallLimit;
    MotionInput localInput, remoteInput;
    int RemoteButtons => remoteInput == null ? 0 : remoteInput.Held | remoteInput.Edges;
    // type, round, tick, status, phase, input ack, clock, input, two poses
    const int InputOffset = 19, PlayerBytes = InputOffset + 5 + 2 * 17;
    readonly byte[] stateButtons = new byte[5];
    readonly byte[] controls = new byte[11];
    int stateTick, phase, phaseFlags;
    float nextWorld, nextBackup, lastMotion;
    MovementPrediction prediction;
    int previousButtons, inputSequence;
    bool newInput, firstState;

    byte round;
    float lastSend, lastRead;
    string address = "127.0.0.1", localAddress;
    bool waiting, hostPaused;
    int hostHead, hostJacket, hostPack;
    static readonly FieldInfo jetPack = typeof(Pompier).GetField("mJetPackLevel", BindingFlags.NonPublic | BindingFlags.Instance);
    static byte LocalPack => (byte)Mathf.Clamp(Vars.getObjetShopStep("upgrade_jetpack"), 0, 3);
    byte[] pendingGuest;
    float roundStarted;

    // The guest can finish scene loading before the host has player objects.
    void AcceptGuest()
    {
        if (pendingGuest == null || loading) return;
        Costume(GameManager.pompiers[1], pendingGuest[2], pendingGuest[3]);
        jetPack.SetValue(GameManager.pompiers[1], (int)pendingGuest[4]);
        pendingGuest = null;
        waiting = false;
        Time.timeScale = 1;
    }
    static void Costume(Pompier actor, int head, int jacket)
    {
        if (head >= Skins.All.Length || jacket >= Skins.All.Length) throw new FormatException();
        Vars.commonPompierSkinUpdater(actor.mAnim2.GetComponent<SkeletonAnimation>(), head, jacket);
    }
    readonly List<Component> actors = new List<Component>();
    static readonly FieldInfo water = typeof(Pompier).GetField("reserveWater", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly FieldInfo dead = typeof(Pompier).GetField("dead", BindingFlags.NonPublic | BindingFlags.Instance);

    void LobbyUI()
    {
        Panel(175, 71, 930, 578, L("Играть вдвоём", "Co-op"));
        if (Button(832, 84, 192, 48, L("Гардероб", "Wardrobe"), false, 20)) { Dress(); return; }
        if (!choosing && link == null)
        {
            if (Button(318, 188, 644, 68, L("На одной клавиатуре", "Share a keyboard"), true)) ChooseTogether();
            Label(204, 268, 872, 44, L("Игрок 2    ", "Player 2    ") + keys[6] + " / " + keys[7] + L(" — ходьба     ", " — walk     ") + keys[8] + " / " + keys[9] +
                L(" — угол     ", " — aim     ") + keys[10] + L(" — прыжок     ", " — jump     ") + keys[11] + L(" — вода", " — spray"), 19, Ice);
            Fill(239, 343, 802, 2, Steel);
            Label(201, 356, 878, 53, L("Локальная сеть", "Local network"), 26, Gold);
            if (Button(297, 424, 686, 61, L("Создать комнату", "Create room"))) Connect(null);
            address = Field(297, 505, 336, address, 15);
            if (Button(650, 501, 333, 60, L("Подключиться", "Join"))) Connect(address);
            Label(220, 578, 840, 39, L("Введите IPv4 ведущего. TCP/UDP ", "Enter the host's IPv4 address. TCP/UDP ") + LanLink.Port, 19, Ice);
        }
        else if (!choosing)
        {
            Label(211, 210, 858, 63, Guest ? L("Ведущий   ", "Host   ") + address : L("Адрес комнаты   ", "Room address   ") + localAddress, 27, Gold);
            Label(210, 294, 860, 55, link.ready ? (Guest ? L("Ведущий выбирает карту", "Host is choosing a level") : L("Напарник подключён", "Partner connected")) + (link.UdpActive(Now) ? "   ·   UDP" : "   ·   TCP") :
                Guest ? L("Подключение…", "Connecting…") : L("Ожидание напарника…", "Waiting for partner…"), 25);
            if (!Guest && link.ready && Button(326, 372, 628, 66, L("Выбрать карту", "Choose a level"), true)) ChooseTogether();
            if (Button(405, 498, 470, 61, L("Отключиться", "Disconnect"))) Disconnect(null);
        }
        if (choosing)
        {
            Fill(180, 156, 920, 485, Navy);
            Label(220, 187, 840, 62, L("Выберите набор уровней", "Choose levels"), 29, Ice);
            if (Button(360, 279, 560, 67, L("Кампания", "Campaign"), true)) { copying = false; Show(Page.Levels); }
            if (Button(360, 367, 560, 67, L("Мои уровни", "My levels"))) Library();
            if (Button(438, 499, 404, 59, L("Назад", "Back"))) { choosing = coop = false; }
        }
    }
    bool choosing;
    void ChooseTogether() { choosing = coop = true; }

    void Connect(string ip)
    {
        try
        {
            if (ip == null)
            {
                localAddress = UnityEngine.Network.player.ipAddress;
            }
            link = new LanLink(ip);
            Application.runInBackground = true;
            lastRead = lastSend = Now;
        }
        catch (Exception ex) { Notify(L("Не удалось подключиться. ", "Connection failed. ") + ex.Message); }
    }

    void Disconnect(string reason)
    {
        // Preserve an unsaved editor session. In other cases a host can
        // accept a replacement guest directly in the lobby.
        bool editing = page == Page.Editor || (playing && afterPlay == Page.Editor);
        bool reopen = !editing && reason != null && link != null && link.ready && !Guest;
        if (link != null) link.Dispose();
        link = null;
        waiting = hostPaused = false;
        pendingGuest = null;
        prediction = null;
        remoteInput = null;
        choosing = coop = false;
        Application.runInBackground = false;
        if (playing)
        {
            if (!editing) afterPlay = Page.Lobby;
            if (!loading) Leave();
            else if (page != Page.None) Show(afterPlay);
            else exitAfterLoad = true;
        }
        else if (!editing) Show(Page.Lobby);
        if (reopen)
        {
            Connect(null);
            if (link != null) Notify(L("Напарник вышел. Комната снова открыта", "Partner left. Room reopened"));
        }
        else if (reason != null) Notify(reason);
    }
    bool exitAfterLoad;

    void OnApplicationQuit() { if (link != null) link.Dispose(); }

    void BeginRound()
    {
        if (exitAfterLoad) { exitAfterLoad = false; Leave(); return; }
        var data = FireMap.Parse(custom ?? Campaign(world, level), VarsManager.GameMode, custom == null);
        int bottom = data.Find(6).y;
        foreach (var p in data.pieces) bottom = Math.Max(bottom, p.y);
        foreach (var w in data.walls) bottom = Math.Max(bottom, w.bottom);
        fallLimit = LevelLoader.scaleY(bottom + 5);
        if (!coop) return;
        normalSize = GameManager.mainCamera.orthographicSize;
        backdrop = null;
        foreach (Transform child in Game.panelGame.transform)
        {
            if (child.GetComponent<UITexture>() == null) continue;
            var stretch = child.GetComponent<UIStretch>();
            if (stretch != null) stretch.enabled = false;
            backdrop = child;
            break;
        }
        waitingAtExit = 0;
        watching = partnerPaused = false;
        var pair = GameManager.pompiers;
        Costume(pair[0], Head, Jacket);
        Physics.IgnoreCollision(pair[0].mainCollider, pair[1].mainCollider);
        pair[1].gameObject.AddComponent<Passenger>();
        if (link == null) return;
        prediction = Guest ? new MovementPrediction() : null;
        firstState = true;
        havePhysicsSample = false;
        newInput = false;
        inputSequence = lastTimed = stateTick = phase = 0;
        phaseFlags = -1;
        nextWorld = nextBackup = 0;
        localInput = new MotionInput();
        remoteInput = new MotionInput();
        nextSend = transit = 0;
        peer.active = false;
        previousButtons = -1;
        ResetWorld();
        foreach (Transform child in Game.panelGame.transform)
        {
            Component obj = child.GetComponent<BaseEntity>();
            if (obj == null) obj = child.GetComponent<UpDown>();
            if (obj == null) obj = child.GetComponent<BlocSwitch>();
            if (obj != null) AddActor(obj);
            var relic = child.GetComponent<ObjetCache>();
            if (relic != null)
            {
                relics.Add(relic);
                originalRelics |= 1 << relic.idObjet;
            }
            if (Guest)
            {
                var pickup = child.GetComponent<BaseSpawnable>();
                if (pickup is Coin || pickup is Tank) pickup.Deleted = true;
            }
        }
        if (Guest)
        {
            Costume(pair[0], hostHead, hostJacket);
            jetPack.SetValue(pair[0], hostPack);
            Costume(pair[1], Head, Jacket);
            link.Send(new byte[] { Loaded, round, (byte)Head, (byte)Jacket, LocalPack });
        }
        else AcceptGuest();
        if (waiting) Time.timeScale = 0;
    }

    void TeamHud()
    {
        if (hostPaused) Label(215, 115, 850, 62, partnerPaused ? L("Пауза у ведущего", "Host paused") : L("Пауза", "Paused"), 31, Gold);
        if (waiting) Label(231, 292, 818, 92, L("Ожидание напарника…", "Waiting for partner…"), 32, Gold);
        if (loading || GameManager.pompiers == null || GameManager.pompiers.Count < 2) return;
        TeamInfo();
        for (int i = 0; i < 2; i++)
        {
            var player = GameManager.pompiers[i];
            var pos = GameManager.mainCamera.WorldToScreenPoint(player.transform.position);
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            float x = 640 + (pos.x - Screen.width * .5f) / scale, y = 360 - (pos.y - Screen.height * .5f) / scale - 83;
            if ((bool)dead.GetValue(player)) continue;
            if ((Game.Player1.transform.localPosition - GameManager.pompiers[1].transform.localPosition).sqrMagnitude < 2500)
                x += i == 0 ? -26 : 26;
            Fill(x - 24, y, 48, 26, Navy);
            Label(x - 24, y, 48, 24, "P" + (i + 1), 17, i == 0 ? Gold : Ice);
            Fill(x - 24, y + 23, 48 * (float)water.GetValue(player), 4, Color.cyan);
        }
    }

    int Buttons()
    {
        if (page != Page.None || waiting || hostPaused) return 0;
        int mask = 0;
        for (int i = 0; i < 6; i++) if (Held(i)) mask |= 1 << i;
        return mask;
    }

    void NetworkUpdate()
    {
        if (link == null) return;
        if (remoteInput != null) remoteInput.BeginFrame();
        link.Poll(Receive);
        link.PollMotion(Now, ReceiveMotion);
        if (remoteInput != null && Now - lastMotion > .4f) remoteInput.Release();
        RenderWorld();
        if ((Guest || link.Connected) && Now - lastRead > 15) throw new IOException(L("Нет ответа", "No response"));
        if (!link.ready) { if (!Guest && !link.Connected) lastRead = Now; return; }
        if (waiting && playing && !loading && Now - roundStarted > 25) throw new IOException(L("Не удалось начать раунд", "Could not start the round"));
        UpdateView();
        if (Guest && playing && !loading && !waiting && page == Page.None && Keys.GetKeyDown(KeyCode.Escape))
        {
            link.Send(new byte[] { PauseRequest, round, 1 });
            Show(Page.Pause);
            Time.timeScale = 0;
        }
        bool active = playing && !loading && Game != null && !waiting;
        if (!active)
        {
            if (Now - lastSend < 1f) return;
            link.Send(new byte[] { Heartbeat });
        }
        else if (Guest)
        {
            PreviewDrops();
            int keys = Buttons();
            bool changed = keys != previousButtons;
            if (!changed && Now < nextSend) return;
            previousButtons = keys;
            var pos = GameManager.pompiers[1].transform.localPosition;
            int sequence = prediction.Record(pos.x, pos.y, (float)water.GetValue(GameManager.pompiers[1]));
            sentAt[sequence & 255] = Now;
            var packet = controls;
            packet[0] = Controls;
            packet[1] = round;
            Buffer.BlockCopy(BitConverter.GetBytes(sequence), 0, packet, 2, 4);
            EncodeInput(packet, 6, keys, 1);
            if (!link.SendMotion(Now, packet) || changed || Now >= nextBackup)
            {
                link.Send(packet);
                nextBackup = Now + .08f;
            }
        }
        else
        {
            // Capture the host position in the frame that consumes the input,
            // before the next physics step. Do not defer it to a later snapshot.
            if (!newInput && Now < nextSend && previousButtons == Buttons()) return;
            SendState();
            newInput = false;
        }
        lastSend = Now;
        if (nextSend <= Now) nextSend = Mathf.Max(nextSend + SendPeriod, Now + SendPeriod * .25f);
    }

    // The loader must spawn the same set of optional enemies in both scenes.
    int roomSecrets;
    public static bool RoomSecret(int id) => GuestWorld() && id >= 0 && id < 16
        ? (app.roomSecrets & (1 << id)) != 0 : VarsManager.getSecret(id);

    void SendStart()
    {
        round++; remoteInput = null; waiting = true; pendingGuest = null; roundStarted = Now;
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write(StartLevel); w.Write(round); w.Write((byte)world); w.Write((byte)level); w.Write((byte)VarsManager.GameMode);
            w.Write((byte)Head); w.Write((byte)Jacket);
            roomSecrets = 0;
            for (int i = 1; i < 16; ++i) if (VarsManager.getSecret(i)) roomSecrets |= 1 << i;
            w.Write((ushort)roomSecrets); w.Write(LocalPack);
            if (custom != null) w.Write(custom);
            link.Send(ms.ToArray());
        }
    }

    void Receive(byte[] message)
    {
        lastRead = Now;
        if (message[0] == Heartbeat) return;
        if (!Guest)
        {
            if (!playing || message.Length < 2 || message[1] != round) return;
            if (message[0] == Loaded && waiting && message.Length == 5 && message[4] <= 3)
            {
                pendingGuest = message;
                AcceptGuest();
            }
            if (message[0] == PauseRequest && message.Length == 3 && !loading && !won)
            {
                if (message[2] == 1 && page == Page.None && !waiting) { partnerPaused = true; Game.btnPause(); }
                if (message[2] == 0 && page == Page.Pause) Resume();
            }
            if (message[0] == Collect && message.Length == 10 && !loading && !waiting)
                Claim(BitConverter.ToInt32(message, 2), BitConverter.ToInt32(message, 6));
            if (message[0] == Controls) ReceiveMotion(message);
            return;
        }
        if (message[0] == Return) { if (loading) exitAfterLoad = true; else Leave(); return; }
        if (message.Length < 2) throw new FormatException();
        if (message[0] == StartLevel)
        {
            if (message.Length < 10 || message[9] > 3 || loading) throw new FormatException();
            roomSecrets = BitConverter.ToUInt16(message, 7);
            hostPack = message[9];
            hostHead = message[5]; hostJacket = message[6];
            if (hostHead >= Skins.All.Length || hostJacket >= Skins.All.Length) throw new FormatException();
            round = message[1];
            int w = message[2], n = message[3], mode = message[4];
            if (w < 1 || w > 3 || n > 24 || (mode != 1 && mode != 2 && mode != 4)) throw new FormatException();
            byte[] mapData = null;
            if (n == 0)
            {
                byte[] payload = new byte[message.Length - 10];
                Buffer.BlockCopy(message, 10, payload, 0, payload.Length);
                var data = FireMap.Parse(payload);
                data.Validate();
                mapData = data.Bytes();
            }
            coop = true;
            waiting = true; roundStarted = Now;
            Launch(w, n, mapData, Page.Lobby);
            VarsManager.setGameModeTemporally(mode);
        }
        else if (message[0] == Snapshot && message[1] == round && playing && !loading)
        {
            waiting = false;
            using (var r = new BinaryReader(new MemoryStream(message))) ReadState(message, r);
        }
    }

    static void Position(BinaryWriter w, Component c)
    {
        var p = c.transform.localPosition;
        w.Write(p.x); w.Write(p.y);
    }
    static Vector3 ReadPosition(BinaryReader r, Component c)
    {
        float x = r.ReadSingle(), y = r.ReadSingle();
        if (!(Math.Abs(x) < 100000 && Math.Abs(y) < 100000)) throw new FormatException();
        return new Vector3(x, y, c == null ? 0 : c.transform.localPosition.z);
    }

    void FixedUpdate()
    {
        if (link == null || !playing || loading || waiting || hostPaused ||
            page != Page.None || Game == null || Game.Status != GameManager.RUNNING) return;
        var local = GameManager.pompiers[Guest ? 1 : 0].transform;
        beforePhysics = local.position;
        havePhysicsSample = true;
        if (!Guest) return;
        float x, y;
        prediction.Step(Time.fixedDeltaTime, out x, out y);
        if (x != 0 || y != 0)
            local.localPosition += new Vector3(x, y, 0);
    }

    void EncodeInput(byte[] packet, int offset, int keys, int player)
    {
        var aim = GameManager.pompiers[player].shotDir;
        localInput.Encode(packet, offset, keys, aim.x, aim.y);
    }

    void ApplyAim(int player)
    {
        lastMotion = Now;
        GameManager.pompiers[player].shotDir = new Vector2(remoteInput.X, remoteInput.Y);
    }

    // Keep UDP isolated from the reliable command dispatcher: it can never
    // start levels, grant pickups, pause the game or change the round.
    void ReceiveMotion(byte[] data)
    {
        if (!playing || loading || waiting || data.Length < 2 || data[1] != round) return;
        if (!Guest)
        {
            if (data[0] != Controls || data.Length != controls.Length ||
                !remoteInput.Accept(BitConverter.ToInt32(data, 2), data, 6)) return;
            inputSequence = remoteInput.Sequence;
            ApplyAim(1);
            newInput = true;
            lastRead = Now;
            return;
        }
        if (data[0] != PlayerFrame || data.Length != PlayerBytes || firstState || hostPaused ||
            page != Page.None || data[6] != 0) return;
        try
        {
            using (var r = new BinaryReader(new MemoryStream(data))) ReadPlayers(data, r);
        }
        catch (FormatException) { } // Ignore malformed datagrams.
    }

    void SendState()
    {
        int status = won ? 2 : page == Page.Result ? 3 : page != Page.None ? 1 : 0;
        int flags = status;
        for (int i = 0; i < 2; i++)
            if ((bool)dead.GetValue(GameManager.pompiers[i])) flags |= 4 << i;
        // A reliable transition is a barrier. UDP from either side of a
        // respawn, pause or finish cannot overtake the transition itself.
        bool transition = flags != phaseFlags;
        if (transition) { phaseFlags = flags; phase++; }
        using (var ms = new MemoryStream())
        using (var w = new BinaryWriter(ms))
        {
            w.Write(PlayerFrame); w.Write(round); w.Write(++stateTick);
            w.Write((byte)status); w.Write(phase); w.Write(inputSequence); w.Write(Time.time);
            int buttons = Buttons();
            bool changed = previousButtons != buttons;
            previousButtons = buttons;
            EncodeInput(stateButtons, 0, previousButtons, 0);
            w.Write(stateButtons);
            for (int i = 0; i < 2; i++)
            {
                var p = GameManager.pompiers[i];
                Position(w, p);
                w.Write((float)water.GetValue(p)); w.Write((bool)dead.GetValue(p));
                w.Write(p.GetComponent<Rigidbody>().velocity.y);
            }
            bool fast = flags == 0 && link.SendMotion(Now, ms.ToArray());
            if (fast && !changed && !transition && Now < nextWorld) return;
            nextWorld = Now + .05f;
            w.Write(partnerPaused);
            w.Write((byte)Game.life); w.Write(Game.pieceOwned);
            w.Write(Game.savedDudeA); w.Write(Game.savedDudeB); w.Write(Game.savedDudeC);
            WriteDrops(w);
            WriteWorld(w);
            var snapshot = ms.ToArray();
            snapshot[0] = Snapshot;
            link.Send(snapshot);
        }
    }

    struct Pose
    {
        public Vector3 position;
        public float water, speed;
        public bool dead;
    }

    readonly Pose[] poses = new Pose[2];
    void ReadPlayers(byte[] data, BinaryReader r)
    {
        r.ReadInt16(); // type and round
        int tick = r.ReadInt32();
        int status = r.ReadByte();
        int generation = r.ReadInt32();
        int acknowledged = r.ReadInt32();
        float clock = r.ReadSingle();
        if (!(clock >= 0 && clock < 10000000) || acknowledged < 0 ||
            acknowledged > prediction.Sent) throw new FormatException();
        r.ReadInt32(); r.ReadByte(); // MotionInput reads the five bytes in place.
        for (int i = 0; i < 2; i++)
        {
            poses[i].position = ReadPosition(r, GameManager.pompiers[i]);
            poses[i].water = r.ReadSingle();
            poses[i].dead = r.ReadBoolean();
            poses[i].speed = r.ReadSingle();
            if (!(poses[i].water >= 0 && poses[i].water <= 1.01f &&
                  Math.Abs(poses[i].speed) < 10000)) throw new FormatException();
        }
        if (data[0] == Snapshot) { phase = generation; serverTime = clock; }
        else if (generation != phase || poses[0].dead || poses[1].dead) return;
        if (!remoteInput.Accept(tick, data, InputOffset)) return;
        ApplyAim(0);
        SampleDelay(acknowledged);
        for (int i = 0; i < 2; i++)
        {
            var p = GameManager.pompiers[i];
            var position = poses[i].position;
            float amount = poses[i].water, speed = poses[i].speed;
            bool down = poses[i].dead;
            bool wasDown = (bool)dead.GetValue(p);
            if (i == 1)
            {
                if (!firstState && !down && !wasDown && status == 0 && !hostPaused &&
                    prediction.Confirm(acknowledged, position.x, position.y))
                {
                    float current = (float)water.GetValue(p);
                    water.SetValue(p, prediction.ReconcileWater(acknowledged, amount, current));
                    continue;
                }
                // Initial spawn, pause, death and discontinuities invalidate the
                // history. Never replay pre-respawn commands at a checkpoint.
                prediction.Rebase();
                havePhysicsSample = false;
            }
            water.SetValue(p, amount);
            var body = p.GetComponent<Rigidbody>();
            if (i == 0 && status == 0 && !down && !wasDown)
            {
                peer.Push(p.transform, position, clock, firstState || hostPaused);
                var v = body.velocity;
                body.velocity = new Vector3(v.x, Mathf.Lerp(v.y, speed, .55f), 0);
                continue;
            }
            if (i == 0) peer.active = false;
            p.transform.localPosition = position;
            if (down && !wasDown)
            {
                applyingDeath = true;
                try { p.setTimeBlink(0); p.laMort(); }
                finally { applyingDeath = false; }
            }
            if (!down && wasDown) { dead.SetValue(p, false); body.useGravity = true; p.setTimeBlink(1); }
            body.velocity = new Vector3(i == 1 ? 0 : body.velocity.x, speed, 0);
        }
    }

    void ReadState(byte[] message, BinaryReader r)
    {
        if (message.Length < PlayerBytes || message[6] > 3) throw new FormatException();
        int status = message[6];
        // Even if UDP already delivered a newer pose, the reliable world's
        // pickups and events must still be consumed in order.
        ReadPlayers(message, r);
        partnerPaused = !r.ReadBoolean() && status == 1;
        int lives = r.ReadByte();
        if (Game.life != lives) { Game.life = lives; Game.updateLifeUI(); }
        int total = r.ReadInt32();
        bool a = r.ReadBoolean(), b = r.ReadBoolean(), c = r.ReadBoolean();
        if (a != Game.savedDudeA || b != Game.savedDudeB || c != Game.savedDudeC)
        {
            Game.savedDudeA = a; Game.savedDudeB = b; Game.savedDudeC = c;
            Game.updateDudesUI();
        }
        ReadDrops(r, total, status);
        ReadWorld(r);
        if (ledger.Settle(status == 2 && custom == null && level > 0))
        {
            Vars.addCoins(ledger.Total);
            Vars.addXp(roundXp);
            PlayerPrefs.Save();
        }
        firstState = false;
        if (hostPaused && status == 0 && page == Page.Pause) Show(Page.None);
        hostPaused = status == 1;
        if (status >= 2) { if (page != Page.Result) Result(status == 2); }
        else if (status == 1 || page == Page.Pause) Time.timeScale = 0;
        else
        {
            Time.timeScale = 1;
            if (Game.Status == GameManager.PAUSED) Game.Status = GameManager.RUNNING;
        }
    }
}
