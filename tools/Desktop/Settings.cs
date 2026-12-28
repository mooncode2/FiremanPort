using static DesktopText;
using UnityEngine;
using System;
using Keys = UnityEngine.Input;

public sealed partial class FiremanDesktop
{
    const string Pref = "FiremanPC.";
    static readonly KeyCode[] actions = { KeyCode.LeftArrow,KeyCode.RightArrow,KeyCode.UpArrow,KeyCode.DownArrow,
        KeyCode.W,KeyCode.X,KeyCode.Q,KeyCode.D,KeyCode.Z,KeyCode.S,KeyCode.A,KeyCode.E };
    static readonly string[] labels = { "Влево", "Вправо", "Струя вверх", "Струя вниз", "Прыжок", "Вода" };
    static readonly string[] labelsEn = { "Left", "Right", "Aim up", "Aim down", "Jump", "Spray" };
    static readonly int[] caps = { 30, 60, 90, 120, 144, 0 };
    static readonly int[] widths = { 960, 1280, 1600, 1920, 2560, 3840 };
    readonly KeyCode[] keys = new KeyCode[24];
    int tab, binding = -1, limit, resolution, oldWidth, oldHeight;
    bool sync, showFps, fullscreen, oldFull;
    float fps, music, effects, opacity, confirmUntil;
    readonly Vector3[] sizes = new Vector3[4];
    GameManager hudGame;
    UISprite[] hudButtons;
    float hudScale;
    int visibility;
    Vector3 lastMouse;
    bool mouseMode;
    static int Read(string name, int fallback = 0) => PlayerPrefs.GetInt(Pref + name, fallback);
    static void Save(string name, int value) => PlayerPrefs.SetInt(Pref + name, value);

    void ReadSettings()
    {
        limit = Mathf.Clamp(Read("fps", 1), 0, caps.Length - 1);
        sync = Read("vsync") != 0;
        showFps = Read("counter") != 0;
        visibility = Mathf.Clamp(Read("hud", 1), 0, 2);
        opacity = Read("opacity", 75) * .01f;
        hudScale = Read("size", 100) * .01f;
        music = Read("music", AudioPlayerEx.MusicEnabled ? 100 : 0) * .01f;
        effects = Read("effects", AudioPlayerEx.SoundEnabled ? 100 : 0) * .01f;
        for (int i = 0; i < keys.Length; i++) keys[i] = (KeyCode)Read("key" + i, (int)Default(i));
        FrameRate();
        Audio();
        int width = Read("width", 1280), height = Read("height", 720);
        bool full = Read("full") != 0;
        int arg;
        if (int.TryParse(Environment.GetEnvironmentVariable("FIREMAN_WIDTH"), out arg) && arg >= 320 && arg <= 8192) width = arg;
        if (int.TryParse(Environment.GetEnvironmentVariable("FIREMAN_HEIGHT"), out arg) && arg >= 200 && arg <= 8192) height = arg;
        string mode = Environment.GetEnvironmentVariable("FIREMAN_FULLSCREEN");
        if (mode == "0" || mode == "1") full = mode == "1";
        if (width != Screen.width || height != Screen.height || full != Screen.fullScreen)
            Screen.SetResolution(width, height, full);
    }

    static KeyCode Default(int i) => i < 12 ? actions[i] : i == 16 ? KeyCode.Space : i == 17 ? KeyCode.LeftControl : KeyCode.None;
    void FrameRate()
    {
        QualitySettings.vSyncCount = sync ? 1 : 0;
        Application.targetFrameRate = caps[limit] == 0 ? -1 : caps[limit];
        Save("vsync", sync ? 1 : 0);
        Save("fps", limit);
        Save("counter", showFps ? 1 : 0);
    }

    // AudioPlayerEx uses two music sources for crossfades and a separate pool for effects.
    public static void EffectsVolume(AudioSource s, float v) => s.volume = v * (app == null ? 1 : app.effects);
    public static void MusicVolume(AudioSource s, float v) => s.volume = v * (app == null ? 1 : app.music);
    void Audio()
    {
        if (AudioPlayerEx.SoundEnabled != (effects > 0)) AudioPlayerEx.toggleSound();
        if (AudioPlayerEx.MusicEnabled != (music > 0)) AudioPlayerEx.toggleMusic();
        var manager = (SoundManager)FindObjectOfType(typeof(SoundManager));
        if (manager != null)
            foreach (var s in manager.GetComponents<AudioSource>())
                if (s.clip != null) s.volume = s.clip.name.StartsWith("music_") ? music : effects;
        Save("music", Mathf.RoundToInt(100 * music));
        Save("effects", Mathf.RoundToInt(100 * effects));
    }

    public static bool OpenSettings()
    {
        if (app == null || app.page == Page.Settings) return true;
        app.back = app.page;
        app.Show(Page.Settings);
        app.fullscreen = Screen.fullScreen;
        app.resolution = Array.IndexOf(widths, Screen.width);
        if (app.resolution < 0) app.resolution = 1;
        return true;
    }

    void Restore()
    {
        if (confirmUntil == 0) return;
        confirmUntil = 0;
        Screen.SetResolution(oldWidth, oldHeight, oldFull);
        fullscreen = oldFull;
        resolution = Mathf.Max(0, Array.IndexOf(widths, oldWidth));
    }
    void CloseSettings()
    {
        Restore();
        PlayerPrefs.Save();
        Show(back);
    }

    void UpdateSettings()
    {
        fps = Mathf.Lerp(fps, 1 / Mathf.Max(.001f, Time.unscaledDeltaTime), .05f);
        if (confirmUntil > 0 && Now > confirmUntil) Restore();
        if (Keys.mousePosition != lastMouse) { lastMouse = Keys.mousePosition; mouseMode = true; }
    }

    bool Pointer(int i)
    {
        if (i >= 6 || Game == null || page != Page.None || visibility == 2 || opacity <= 0 ||
            !Keys.GetMouseButton(0) || Game.Status != GameManager.RUNNING) return false;
        var sprite = i == 0 ? Game.uiLeft : i == 1 ? Game.uiRight : i == 4 ? Game.uiJump : i == 5 ? Game.uiShoot : null;
        if (sprite == null || !sprite.gameObject.activeInHierarchy) return false;
        var anchor = sprite.GetComponent<UIAnchor>();
        var camera = anchor != null && anchor.uiCamera != null ? anchor.uiCamera : NGUITools.FindCameraForLayer(sprite.gameObject.layer);
        if (camera == null) return false;
        var pos = camera.WorldToScreenPoint(sprite.transform.position);
        float reach = Screen.height * .087f * hudScale;
        var delta = Keys.mousePosition - pos;
        if (delta.x * delta.x + delta.y * delta.y > reach * reach) return false;
        mouseMode = true;
        return true;
    }

    bool Held(int i)
    {
        bool pressed = keys[i] != KeyCode.None && Keys.GetKey(keys[i]);
        if (keys[i + 12] != KeyCode.None) pressed |= Keys.GetKey(keys[i + 12]);
        if (pressed) mouseMode = false;
        return pressed || Pointer(i);
    }

    public static bool Key(KeyCode action)
    {
        if (app == null) return Keys.GetKey(action);
        int i = Array.IndexOf(actions, action);
        if (i < 0) return Keys.GetKey(action);
        if (app.page != Page.None || app.loading || app.waiting || app.hostPaused) return false;
        if (app.playing && app.link != null)
        {
            if (i >= 6) return app.Guest ? app.Held(i - 6) : (app.RemoteButtons & (1 << (i - 6))) != 0;
            if (app.Guest) return (app.RemoteButtons & (1 << i)) != 0;
        }
        return app.Held(i);
    }
    public static bool Alias(KeyCode original, KeyCode alternate) => app == null ?
        Keys.GetKey(original) || Keys.GetKey(alternate) : Key(original);

    void UpdateHud()
    {
        if (Game.Status != GameManager.RUNNING) return;
        bool first = hudGame != Game;
        hudGame = Game;
        float a = visibility == 2 || visibility == 1 && !mouseMode ? 0 : opacity;
        if (first) hudButtons = new[] { Game.uiLeft, Game.uiRight, Game.uiShoot, Game.uiJump };
        var buttons = hudButtons;
        for (int i = 0; i < buttons.Length; i++)
        {
            if (first) sizes[i] = buttons[i].transform.localScale;
            if (buttons[i].transform.localScale != sizes[i] * hudScale) buttons[i].transform.localScale = sizes[i] * hudScale;
            buttons[i].alpha = a;
        }
        Game.uiPad.alpha = a;
        Game.uiPadBackground.alpha = .3f * a;
    }

    void Slider(int y, string caption, ref float value, float min = 0, float max = 1)
    {
        Label(204, y, 322, 55, caption, 25, Ice);
        var r = new Rect(550, y, 418, 55);
        if ((Ev.type == EventType.MouseDown || Ev.type == EventType.MouseDrag) && Ev.button == 0 && r.Contains(Ev.mousePosition))
        {
            value = Mathf.Round(Mathf.Lerp(min, max, (Ev.mousePosition.x - 565) / 388) * 100) / 100;
            Ev.Use();
        }
        float length = 388 * Mathf.InverseLerp(min, max, value);
        Fill(565, y + 21, 388, 14, Navy);
        Fill(565, y + 21, length, 14, Gold);
        Icon("Button_Star", 544 + length, y + 7, 42, 42);
        Label(973, y, 110, 55, Mathf.RoundToInt(value * 100) + "%", 24);
    }

    void SettingsUI()
    {
        Panel(140, 40, 1000, 640, L("Настройки", "Settings"));
        if (confirmUntil > 0)
        {
            Label(150, 220, 980, 60, L("Сохранить режим экрана?  ", "Keep this display mode?  ") + Mathf.CeilToInt(confirmUntil - Now), 32);
            if (Button(300, 366, 315, 70, L("Сохранить", "Save"), true))
            {
                Save("width", Screen.width); Save("height", Screen.height); Save("full", Screen.fullScreen ? 1 : 0);
                PlayerPrefs.Save();
                confirmUntil = 0;
            }
            if (Button(665, 366, 315, 70, L("Вернуть", "Revert"))) Restore();
            return;
        }
        string[] tabs = { L("Экран", "Display"), L("Звук", "Audio"), L("Клавиши", "Controls"), L("Интерфейс", "Interface") };
        for (int i = 0; i < 4; i++)
            if (Button(174 + i * 236, 141, 224, 54, tabs[i], tab == i)) { tab = i; binding = -1; }
        if (tab == 0)
        {
            int w = widths[resolution];
            if (Button(216, 241, 409, 63, fullscreen ? L("Полный экран", "Fullscreen") : L("В окне", "Windowed"))) fullscreen = !fullscreen;
            if (Button(655, 241, 409, 63, w + " × " + w * 9 / 16 + "    >")) resolution = (resolution + 1) % widths.Length;
            if (Button(216, 327, 409, 63, "VSync    " + (sync ? L("Вкл", "On") : L("Выкл", "Off")), sync)) { sync = !sync; FrameRate(); }
            if (Button(655, 327, 409, 63, L("Лимит FPS    ", "FPS limit    ") + (caps[limit] == 0 ? L("Нет", "None") : caps[limit].ToString())))
            { limit = (limit + 1) % caps.Length; FrameRate(); }
            if (Button(216, 413, 409, 63, L("Счётчик FPS    ", "FPS counter    ") + (showFps ? L("Вкл", "On") : L("Выкл", "Off")), showFps)) { showFps = !showFps; FrameRate(); }
            if (Button(655, 413, 409, 63, L("Применить экран", "Apply display settings"), true))
            {
                oldWidth = Screen.width; oldHeight = Screen.height; oldFull = Screen.fullScreen;
                confirmUntil = Now + 12;
                Screen.SetResolution(w, w * 9 / 16, fullscreen);
            }
            Label(160, 480, 960, 60, sync ? L("При VSync частоту задаёт монитор", "VSync follows your monitor's refresh rate") : L("Новый режим нужно подтвердить за 12 секунд", "Confirm the new display mode within 12 seconds"), 21, Ice);
            Fill(216, 553, 848, 2, Steel);
            Label(216, 572, 246, 59, L("Язык игры", "Language"), 24, Ice);
            if (Button(476, 572, 281, 59, "Русский", !DesktopText.English)) SetLanguage(false);
            if (Button(782, 572, 281, 59, "English", DesktopText.English)) SetLanguage(true);
        }
        if (tab == 1)
        {
            float m = music, e = effects;
            Slider(295, L("Музыка", "Music"), ref music);
            Slider(403, L("Эффекты", "Effects"), ref effects);
            if (m != music || e != effects) Audio();
        }
        if (tab == 2) KeyUI();
        if (tab == 3)
        {
            if (Button(322, 232, 636, 60, L("Экранные кнопки    ", "On-screen buttons    ") + new[] { L("Всегда", "Always"), L("Автоскрытие", "Auto-hide"), L("Скрыты", "Hidden") }[visibility]))
            { visibility = (visibility + 1) % 3; Save("hud", visibility); }
            Slider(322, L("Размер", "Size"), ref hudScale, .6f, 1.4f);
            Slider(407, L("Непрозрачность", "Opacity"), ref opacity);
            Save("size", Mathf.RoundToInt(hudScale * 100));
            Save("opacity", Mathf.RoundToInt(opacity * 100));
            if (MenuScene != null && !playing)
            {
                if (Button(322, 510, 636, 60, L("Сложность    ", "Difficulty    ") + (VarsManager.GameMode == 1 ? L("Обычная", "Normal") : VarsManager.GameMode == 2 ? L("Хардкор", "Hardcore") : L("Экстрим", "Extreme"))))
                {
                    if (VarsManager.HasOtherGameMode()) MenuScene.OnToggleMode();
                    else Notify(L("Другие режимы откроются при прохождении", "Play the campaign to unlock other modes"));
                }
            }
        }
    }

    void KeyUI()
    {
        if (binding >= 0 && Ev.type == EventType.KeyDown && Ev.keyCode != KeyCode.None)
        {
            KeyCode key = Ev.keyCode;
            Ev.Use();
            if (key != KeyCode.Escape && key != KeyCode.F2)
            {
#if FIREMAN_MAC
                if (key == KeyCode.Backspace) key = KeyCode.None;
#endif
                if (key == KeyCode.Delete) key = KeyCode.None;
                int duplicate = Array.IndexOf(keys, key);
                if (key != KeyCode.None && duplicate >= 0 && duplicate != binding) Assign(duplicate, keys[binding]);
                Assign(binding, key);
            }
            binding = -1;
        }
        for (int col = 0; col < 4; col++)
        {
            int x = 369 + 181 * col;
            Label(x, 203, 173, 40, new[] { L("Игрок 1", "Player 1"), L("Запасная", "Alternate"), L("Игрок 2", "Player 2"), L("Запасная", "Alternate") }[col], 20, Gold);
            for (int row = 0; row < 6; row++)
            {
                int i = row + new[] { 0, 12, 6, 18 }[col];
                int y = 249 + 54 * row;
                if (col == 0) Label(165, y, 196, 47, (English ? labelsEn : labels)[row], 21, Ice);
                if (Button(x, y, 173, 47, binding == i ? "…" : keys[i] == KeyCode.None ? "–" : keys[i].ToString(), binding == i, 19)) binding = i;
            }
        }
        Label(179, 588, 633, 50, L("Esc отменяет выбор, Delete очищает клавишу", "Esc cancels, Delete clears the binding"), 20);
        if (Button(839, 587, 242, 53, L("Сбросить", "Reset"))) { for (int i = 0; i < keys.Length; i++) Assign(i, Default(i)); binding = -1; }
    }
    void Assign(int i, KeyCode k) { keys[i] = k; Save("key" + i, (int)k); }
}
