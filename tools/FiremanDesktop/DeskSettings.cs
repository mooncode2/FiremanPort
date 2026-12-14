using System;
using System.Collections.Generic;
using UnityEngine;

namespace FiremanDesktop
{
    internal sealed partial class DeskUi
    {
        private const string Pref = "Fireman.";
        private static readonly KeyCode[,] Defaults = {
            { KeyCode.LeftArrow, KeyCode.None }, { KeyCode.RightArrow, KeyCode.None },
            { KeyCode.UpArrow, KeyCode.None }, { KeyCode.DownArrow, KeyCode.None },
            { KeyCode.W, KeyCode.Space }, { KeyCode.X, KeyCode.LeftControl }, { KeyCode.Escape, KeyCode.None }
        };
        private static KeyCode[,] bindings = (KeyCode[,])Defaults.Clone();
        private static readonly int[] Limits = { 30, 60, 90, 120, 144, 165, 240, -1 };
        private static readonly int[,] CommonSizes = { { 800, 480 }, { 960, 540 }, { 1024, 600 },
            { 1152, 648 }, { 1280, 720 }, { 1366, 768 }, { 1600, 900 }, { 1920, 1080 }, { 2560, 1440 } };
        private struct Display
        {
            internal int Width, Height;
            internal bool Full;
        }
        private List<Display> sizes;
        private Display committed, selected;
        private float previewUntil;
        private int section, binding = -1, limit;
        private bool vsync, showFps, consumeEscape;
        private float framesTime, fps;
        private int frames;
        internal static float MusicVolume = 1, SoundVolume = 1;

        internal void InitializeSettings()
        {
            limit = Array.IndexOf(Limits, PlayerPrefs.GetInt(Pref + "FPS", 60));
            if (limit < 0) limit = 1;
            vsync = PlayerPrefs.GetInt(Pref + "VSync", 0) == 1;
            showFps = PlayerPrefs.GetInt(Pref + "ShowFPS", 0) == 1;
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Pref + "MusicVolume", 1));
            SoundVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Pref + "SoundVolume", 1));
            for (int action = 0; action < 7; action++)
                for (int slot = 0; slot < 2; slot++)
                {
                    KeyCode key = (KeyCode)PlayerPrefs.GetInt(KeyPref(action, slot), (int)Defaults[action, slot]);
                    bindings[action, slot] = Enum.IsDefined(typeof(KeyCode), key) ? key : Defaults[action, slot];
                }
            // Escape remains available for menus, even when an extra pause binding is set.
            bindings[6, 0] = KeyCode.Escape;
            ApplyFrameRate();
            committed.Width = Mathf.Clamp(PlayerPrefs.GetInt(Pref + "Width", Screen.width), 640, 8192);
            committed.Height = Mathf.Clamp(PlayerPrefs.GetInt(Pref + "Height", Screen.height), 360, 4320);
            committed.Full = PlayerPrefs.GetInt(Pref + "Full", Screen.fullScreen ? 1 : 0) == 1;
            if (PlayerPrefs.HasKey(Pref + "Width"))
                ApplyDisplay(committed);
        }

        internal static bool Held(int action)
        {
            return TestKey(bindings[action, 0], false) || TestKey(bindings[action, 1], false);
        }

        internal static bool PausePressed()
        {
            return TestKey(bindings[6, 0], true) || TestKey(bindings[6, 1], true);
        }

        private static bool TestKey(KeyCode key, bool down)
        {
            return key != KeyCode.None && (down ? UnityEngine.Input.GetKeyDown(key) : UnityEngine.Input.GetKey(key));
        }

        internal void OpenSettings(Page back)
        {
            SettingsBack = back;
            Open(Page.Settings);
            section = 0;
            binding = -1;
            selected = new Display { Width = Screen.width, Height = Screen.height, Full = Screen.fullScreen };
            committed = selected;
            GetSizes();
        }

        private void GetSizes()
        {
            sizes = new List<Display>();
            AddSize(selected.Width, selected.Height);
            if (!selected.Full)
                for (int i = 0; i < CommonSizes.GetLength(0); i++) AddSize(CommonSizes[i, 0], CommonSizes[i, 1]);
            foreach (Resolution mode in Screen.resolutions) AddSize(mode.width, mode.height);
            sizes.Sort(delegate(Display a, Display b) { return a.Width == b.Width ?
                a.Height.CompareTo(b.Height) : a.Width.CompareTo(b.Width); });
        }

        private void AddSize(int width, int height)
        {
            if (width < 640 || height < 360) return;
            foreach (Display size in sizes) if (size.Width == width && size.Height == height) return;
            sizes.Add(new Display { Width = width, Height = height, Full = selected.Full });
        }

        private void ApplyFrameRate()
        {
            QualitySettings.vSyncCount = vsync ? 1 : 0;
            Application.targetFrameRate = vsync ? -1 : Limits[limit];
        }

        private static void ApplyDisplay(Display display)
        {
            Screen.SetResolution(display.Width, display.Height, display.Full);
        }

        private void UpdateSettings()
        {
            frames++;
            float now = Time.realtimeSinceStartup;
            if (now - framesTime >= 0.5f)
            {
                fps = frames / (now - framesTime);
                framesTime = now;
                frames = 0;
            }
            if (previewUntil > 0 && now >= previewUntil) CancelDisplay();
        }

        private void CancelDisplay()
        {
            if (previewUntil == 0) return;
            previewUntil = 0;
            ApplyDisplay(committed);
            selected = committed;
            GetSizes();
        }

        private void DrawSettings()
        {
            if (previewUntil > 0)
            {
                Write(55, 132, 890, 54, T("Keep this display mode?", "Оставить этот режим экрана?"));
                Caption(55, 191, 890, 42, T("Reverting in ", "Возврат через ") +
                    Mathf.CeilToInt(previewUntil - Time.realtimeSinceStartup) + T(" seconds", " с"));
                if (Button(new Rect(55, 252, 230, 52), T("Keep", "Оставить"), true))
                {
                    previewUntil = 0;
                    committed = selected;
                    PlayerPrefs.SetInt(Pref + "Width", committed.Width);
                    PlayerPrefs.SetInt(Pref + "Height", committed.Height);
                    PlayerPrefs.SetInt(Pref + "Full", committed.Full ? 1 : 0);
                    PlayerPrefs.Save();
                }
                if (Button(new Rect(305, 252, 230, 52), T("Revert", "Вернуть"), false)) CancelDisplay();
                return;
            }
            string[] tabs = { T("Display", "Экран"), T("Audio", "Звук"), T("Controls", "Управление"),
                T("Game", "Игра") };
            for (int i = 0; i < tabs.Length; i++)
                if (Button(new Rect(30 + i * 236, 94, 224, 44), tabs[i], section == i))
                {
                    section = i;
                    binding = -1;
                }

            if (section == 0) DrawDisplay();
            if (section == 1) DrawAudio();
            if (section == 2) DrawBindings();
            if (section == 3) DrawGame();
        }

        private void DrawDisplay()
        {
            Write(57, 162, 385, 43, T("Display mode", "Режим экрана"));
            if (Button(new Rect(466, 163, 312, 42), selected.Full ? T("Fullscreen", "Полноэкранный") :
                T("Windowed", "Оконный"), false))
            {
                selected.Full = !selected.Full;
                GetSizes();
            }
            Write(57, 222, 385, 43, T("Resolution", "Разрешение"));
            bool previous = Button(new Rect(466, 223, 49, 42), "‹", false);
            bool next = Button(new Rect(729, 223, 49, 42), "›", false);
            GUI.Label(new Rect(520, 223, 204, 42), selected.Width + " × " + selected.Height, toolbar);
            if (previous || next)
            {
                int index = 0;
                for (int i = 0; i < sizes.Count; i++)
                    if (sizes[i].Width == selected.Width && sizes[i].Height == selected.Height) { index = i; break; }
                selected = sizes[(index + (next ? 1 : sizes.Count - 1)) % sizes.Count];
            }
            if (Button(new Rect(796, 223, 152, 42), T("Apply", "Применить"), true))
            {
                previewUntil = Time.realtimeSinceStartup + 12;
                ApplyDisplay(selected);
            }
            Write(57, 303, 385, 43, T("Vertical sync", "Вертикальная синхронизация"));
            if (Toggle(466, 303, vsync))
            {
                vsync = !vsync;
                SetFlag("VSync", vsync);
                ApplyFrameRate();
            }
            Write(57, 364, 385, 43, T("Frame limit", "Лимит кадров"));
            GUI.enabled = !vsync;
            if (Button(new Rect(466, 364, 312, 42), Limits[limit] == -1 ? T("Unlimited", "Без лимита") :
                Limits[limit] + " FPS", false))
            {
                limit = (limit + 1) % Limits.Length;
                PlayerPrefs.SetInt(Pref + "FPS", Limits[limit]);
                PlayerPrefs.Save();
                ApplyFrameRate();
            }
            GUI.enabled = true;
            Write(57, 425, 385, 43, T("FPS counter", "Счётчик FPS"));
            if (Toggle(466, 425, showFps))
            {
                showFps = !showFps;
                SetFlag("ShowFPS", showFps);
            }
        }

        private void DrawAudio()
        {
            Write(57, 170, 385, 43, T("Music", "Музыка"));
            if (Toggle(466, 170, AudioPlayerEx.MusicEnabled)) AudioPlayerEx.toggleMusic();
            Volume(225, "MusicVolume", ref MusicVolume);
            Write(57, 319, 385, 43, T("Sound effects", "Звуковые эффекты"));
            if (Toggle(466, 319, AudioPlayerEx.SoundEnabled))
            {
                AudioPlayerEx.toggleSound();
                Hooks.RefreshAudio(MusicVolume, SoundVolume);
            }
            Volume(374, "SoundVolume", ref SoundVolume);
        }

        private void Volume(int y, string key, ref float value)
        {
            Write(57, y-7, 385, 43, T("Volume", "Громкость"));
            Fill(new Rect(469, y+12, 316, 6), Rim);
            Fill(new Rect(469, y+12, 316 * value, 6), Amber);
            float next = Mathf.Round(GUI.HorizontalSlider(new Rect(466, y+6, 322, 28), value, 0, 1)*100)/100;
            GUI.Label(new Rect(803, y-3, 67, 36), Mathf.RoundToInt(value * 100) + "%", toolbar);
            if (next == value) return;
            float oldMusic = MusicVolume, oldSound = SoundVolume;
            value = next;
            Hooks.RefreshAudio(oldMusic, oldSound);
            PlayerPrefs.SetFloat(Pref + key, value);
            if (Event.current.rawType == EventType.MouseUp) PlayerPrefs.Save();
        }

        private void DrawBindings()
        {
            string[] names = { T("Move left", "Влево"), T("Move right", "Вправо"), T("Aim up", "Прицел вверх"),
                T("Aim down", "Прицел вниз"), T("Jump / jetpack", "Прыжок / ранец"), T("Spray water", "Подать воду"),
                T("Pause", "Пауза") };
            Caption(435, 152, 210, 25, T("Primary", "Основная"));
            Caption(665, 152, 230, 25, T("Alternative", "Дополнительная"));
            for (int action = 0; action < names.Length; action++)
            {
                int y = 183 + action * 49;
                Write(57, y, 340, 40, names[action]);
                for (int slot = 0; slot < 2; slot++)
                {
                    int id = action * 2 + slot;
                    GUI.enabled = action != 6 || slot != 0;
                    if (Button(new Rect(430 + slot * 228, y, 210, 38), binding == id ?
                        T("Press a key…", "Нажмите клавишу…") : KeyName(bindings[action, slot]), binding == id))
                        binding = id;
                }
                GUI.enabled = true;
            }
            if (Button(new Rect(660, 538, 208, 39), T("Reset keys", "Сбросить клавиши"), false))
            {
                bindings = (KeyCode[,])Defaults.Clone();
                StoreBindings();
                binding = -1;
            }
            Caption(57, 530, 565, 47, T("Esc cancels • Delete clears an alternative",
                "Esc отменяет • Delete удаляет дополнительную клавишу"));
            Event e = Event.current;
            if (binding < 0 || e.type != EventType.KeyDown || e.keyCode == KeyCode.None) return;
            int a = binding / 2, s = binding % 2;
            KeyCode key = e.keyCode;
            if (key == KeyCode.Escape)
            {
                consumeEscape = true;
            }
            else if (key == KeyCode.Delete && s == 1)
            {
                bindings[a, s] = KeyCode.None;
                StoreBindings();
            }
            else if ((int)key < (int)KeyCode.Mouse0)
            {
                for (int action = 0; action < 7; action++)
                    for (int slot = 0; slot < 2; slot++)
                        if ((action != a || slot != s) && bindings[action, slot] == key)
                            bindings[action, slot] = bindings[a, s];
                bindings[a, s] = key;
                StoreBindings();
            }
            binding = -1;
            e.Use();
        }

        private static string KeyName(KeyCode key)
        {
            switch (key)
            {
                case KeyCode.None: return "—";
                case KeyCode.LeftArrow: return "←";
                case KeyCode.RightArrow: return "→";
                case KeyCode.UpArrow: return "↑";
                case KeyCode.DownArrow: return "↓";
                case KeyCode.Space: return T("Space", "Пробел");
                default: return key.ToString();
            }
        }

        private static string KeyPref(int action, int slot) { return Pref + "Key." + action + "." + slot; }

        private static void StoreBindings()
        {
            for (int a = 0; a < 7; a++)
                for (int s = 0; s < 2; s++)
                    PlayerPrefs.SetInt(KeyPref(a, s), (int)bindings[a, s]);
            PlayerPrefs.Save();
        }

        private void DrawGame()
        {
            int language = Mathf.Clamp(PlayerPrefs.GetInt(Pref + "Language", 0), 0, 2);
            string[] languages = { T("System", "Системный"), "English", "Русский" };
            Write(57, 169, 385, 43, T("Language", "Язык"));
            if (Button(new Rect(466, 169, 312, 42), languages[language], false))
            {
                PlayerPrefs.SetInt(Pref + "Language", (language + 1) % 3);
                PlayerPrefs.Save();
            }
            Caption(57, 214, 814, 36, T("Campaign text switches when the game is restarted.",
                "Текст кампании переключится после перезапуска игры."));
            Write(57, 273, 385, 43, T("Touch controls overlay", "Сенсорные кнопки на экране"));
            bool touch = PlayerPrefs.GetInt(Pref + "Touch", 0) == 1;
            if (Toggle(466, 273, touch))
            {
                SetFlag("Touch", !touch);
                Hooks.TouchOverlay(GameManager.Instance);
            }
            if (GameManager.Instance == null)
            {
                Write(57, 343, 385, 43, T("Campaign difficulty", "Сложность кампании"));
                string difficulty = VarsManager.GameMode == 4 ? T("Extreme", "Экстрим") :
                    VarsManager.GameMode == 2 ? T("Hardcore", "Хардкор") : T("Normal", "Обычная");
                GUI.enabled = VarsManager.HasOtherGameMode();
                if (Button(new Rect(466, 343, 312, 42), difficulty, false))
                {
                    int mode = VarsManager.GameMode;
                    do { mode = mode == 4 ? 1 : mode * 2; } while (!VarsManager.IsGameModeAvailable(mode));
                    VarsManager.GameMode = mode;
                    if (MenusManager.Instance != null) MenusManager.Instance.SetGameModeLogo();
                }
                GUI.enabled = true;
            }
        }

        private static void SetFlag(string key, bool value)
        {
            PlayerPrefs.SetInt(Pref + key, value ? 1 : 0);
            PlayerPrefs.Save();
        }

        private bool Toggle(int x, int y, bool value)
        {
            return Button(new Rect(x, y, 163, 42), value ? T("On", "Вкл.") : T("Off", "Выкл."), value);
        }
    }
}
