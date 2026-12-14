using UnityEngine;

namespace FiremanDesktop
{
    public static class Hooks
    {
        private static AudioSource[] sources;

        public static void Install()
        {
            if (DeskUi.Instance != null) return;
            var root = new GameObject("Fireman Desktop");
            Object.DontDestroyOnLoad(root);
            DeskUi.Instance = root.AddComponent<DeskUi>();
            DeskUi.Instance.InitializeSettings();
        }

        public static bool BlockNativeInput()
        {
            return DeskUi.Instance != null && DeskUi.Instance.BlocksNative;
        }

        public static bool MenuKeyUp(KeyCode key)
        {
            return (DeskUi.Instance == null || !DeskUi.Instance.Blocking) && global::Input.GetKeyUp(key);
        }

        public static bool GameKeyDown(KeyCode key)
        {
            if (DeskUi.Instance == null) return global::Input.GetKeyDown(key);
            if (DeskUi.Instance.Blocking || !DeskUi.PausePressed()) return false;
            return !OpenPause(GameManager.Instance);
        }

        public static bool OpenSettings()
        {
            if (DeskUi.Instance == null) return false;
            DeskUi.Instance.OpenSettings(Page.None);
            return true;
        }

        public static bool OpenPause(GameManager manager) { return Round.Pause(manager); }

        public static bool FocusPause(GameManager manager, bool paused)
        {
            if (paused && !Round.IsNetwork && manager.Status == GameManager.RUNNING)
                OpenPause(manager);
            return true;
        }

        public static bool Finish(GameManager manager)
        {
            if (!Round.InGame) return false;
            Round.Finish(true);
            return true;
        }

        public static void LevelStarted(GameManager manager)
        {
            Round.LevelStarted(manager);
            TouchOverlay(manager);
        }

        public static void TouchOverlay(GameManager manager)
        {
            if (manager == null || manager.Status != GameManager.RUNNING) return;
            bool show = PlayerPrefs.GetInt("Fireman.Touch", 0) == 1;
            manager.uiLeft.gameObject.SetActive(show);
            manager.uiRight.gameObject.SetActive(show);
            manager.uiJump.gameObject.SetActive(show);
            manager.uiShoot.gameObject.SetActive(show);
            manager.uiPad.gameObject.SetActive(show);
            manager.uiPadBackground.gameObject.SetActive(show);
        }

        public static bool SetLanguage(ref string language)
        {
            int pref = PlayerPrefs.GetInt("Fireman.Language", 0);
            if (pref == 0 && !DeskUi.Russian) return false;
            language = pref == 1 ? "en" : "ru";
            return true;
        }

        public static float ScaleSound(float volume) { return volume * DeskUi.SoundVolume; }
        public static float ScaleMusic(float volume) { return volume * DeskUi.MusicVolume; }
        public static void StoreSources(AudioSource[] items) { sources = items; }

        internal static void RefreshAudio(float oldMusic, float oldSound)
        {
            if (sources == null) return;
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource source = sources[i];
                if (source == null || !source.isPlaying) continue;
                if (i < 2) source.volume = Mathf.Clamp01(source.volume / Mathf.Max(.001f, oldMusic)) * DeskUi.MusicVolume;
                else if (AudioPlayerEx.SoundEnabled)
                    source.volume = oldSound == 0 ? DeskUi.SoundVolume :
                        Mathf.Clamp01(source.volume / oldSound) * DeskUi.SoundVolume;
                else source.Stop();
            }
            if (oldMusic == 0 && DeskUi.MusicVolume > 0 && AudioPlayerEx.MusicEnabled &&
                sources.Length > 0 && sources[0] != null && sources[0].isPlaying)
                sources[0].volume = DeskUi.MusicVolume;
        }

        public static byte[] LevelBytes(TextAsset original) { return Round.Bytes(original); }
        public static bool GuestWorld() { return Round.GuestWorld; }
        public static bool IsSideRound() { return Round.InGame; }
        public static bool HasSecret(int id) { return !Round.InGame && VarsManager.getSecret(id); }
        public static int PetSkin(VarsManager vars) { return Round.InGame ? 0 : vars.getPetSkin(); }

        public static bool PlayerKeyWithAlias(KeyCode key, KeyCode alias, Pompier player)
        {
            return PlayerKey(key, player);
        }

        public static bool PlayerKey(KeyCode key, Pompier player)
        {
            int action;
            if (player.playerIndex == 1 && Round.IsNetwork)
            {
                switch (key)
                {
                    case KeyCode.Q: action = 0; break;
                    case KeyCode.D: action = 1; break;
                    case KeyCode.Z: action = 2; break;
                    case KeyCode.S: action = 3; break;
                    case KeyCode.A: action = 4; break;
                    case KeyCode.E: action = 5; break;
                    default: return false;
                }
                return !Round.FreezeInput && Round.RemoteHeld(action);
            }
            if (DeskUi.Instance != null && DeskUi.Instance.Blocking || Round.FreezeInput) return false;
            if (player.playerIndex != 0) return global::Input.GetKey(key);
            switch (key)
            {
                case KeyCode.LeftArrow: action = 0; break;
                case KeyCode.RightArrow: action = 1; break;
                case KeyCode.UpArrow: action = 2; break;
                case KeyCode.DownArrow: action = 3; break;
                case KeyCode.W: action = 4; break;
                case KeyCode.X: action = 5; break;
                default: return global::Input.GetKey(key);
            }
            return DeskUi.Held(action);
        }

        public static void PlayerDeath(GameManager manager, Pompier player) { Round.Death(manager, player); }
        public static void PlayerTelemetry(Pompier player, float water, bool dead, bool spray)
        {
            Round.PlayerTelemetry(player, water, dead, spray);
        }

        public static Pompier NearestPlayer(GameManager manager, Component subject) { return Round.Closest(manager, subject); }
        public static Vector3 SimulationCamera(Vector3 position, Component subject) { return Round.CameraFor(position, subject); }

        public static bool PlatformContact(UpDown platform, Collision collision, bool stay)
        {
            // The stock platform tracks P1 internally. Carry the guest using its own contact.
            if (!Round.InGame || !Round.IsNetwork || GameManager.pompiers.Count != 2 ||
                collision.gameObject != GameManager.pompiers[1].gameObject) return false;
            if (Round.GuestWorld) return true;
            if (!stay || collision.contacts.Length == 0 || collision.contacts[0].normal.y < 0)
                Round.PlatformForGuest(stay ? platform : null, platform);
            return true;
        }
    }
}
