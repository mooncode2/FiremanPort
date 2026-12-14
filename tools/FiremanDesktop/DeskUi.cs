using System;
using UnityEngine;

namespace FiremanDesktop
{
    internal enum Page { None, Settings, Pause, Lan, Library, Editor, Result }

    internal sealed partial class DeskUi : MonoBehaviour
    {
        internal static DeskUi Instance;
        internal Page Current, SettingsBack;
        internal static bool Russian
        {
            get
            {
                int language = PlayerPrefs.GetInt("Fireman.Language", 0);
                if (language != 0) return language == 2;
                string locale = Environment.GetEnvironmentVariable("LC_ALL");
                if (string.IsNullOrEmpty(locale)) locale = Environment.GetEnvironmentVariable("LC_MESSAGES");
                if (string.IsNullOrEmpty(locale)) locale = Environment.GetEnvironmentVariable("LANG");
                return Application.systemLanguage == SystemLanguage.Russian ||
                    (!string.IsNullOrEmpty(locale) && locale.StartsWith("ru", StringComparison.OrdinalIgnoreCase));
            }
        }

        internal static string T(string en, string ru) { return Russian ? ru : en; }
        private static readonly Color Ink = new Color32(26, 35, 48, 255);
        private static readonly Color Steel = new Color32(43, 57, 73, 255);
        private static readonly Color Rim = new Color32(109, 139, 158, 255);
        private static readonly Color Amber = new Color32(255, 201, 74, 255);
        private static readonly Color Paper = new Color32(244, 245, 229, 255);
        private static readonly Color Dim = new Color32(190, 209, 220, 255);
        private static readonly Color Danger = new Color32(255, 158, 117, 255);
        private Texture2D white;
        private GUIStyle heading, text, small, button, field, toolbar;
        private string notice;
        private float noticeUntil;
        private int blockedFrame = -1;

        internal bool Blocking
        {
            get { return Current != Page.None || Time.frameCount <= blockedFrame; }
        }

        private static bool Home
        {
            get
            {
                MenusManager menu = MenusManager.Instance;
                return menu != null && menu.currentPanel != null && (menu.currentPanel == menu.panelHome ||
                    menu.currentPanel == menu.panelWorldSelect) && !menu.sensTransition;
            }
        }

        private static Rect HomeButtons
        {
            get
            {
                float scale = Mathf.Min(Screen.width / 1000f, Screen.height / 600f);
                float w = 370 * scale, h = 46 * scale;
                return new Rect((Screen.width - w) * .5f, Screen.height - h - 9 * scale, w, h);
            }
        }

        internal bool BlocksNative
        {
            get
            {
                Vector3 mouse = UnityEngine.Input.mousePosition;
                return Blocking || (Home && HomeButtons.Contains(new Vector2(mouse.x, Screen.height - mouse.y)));
            }
        }

        internal void Open(Page page)
        {
            Current = page;
            blockedFrame = Time.frameCount + 1;
        }

        internal void Notify(string message)
        {
            notice = message;
            noticeUntil = Time.realtimeSinceStartup + 5f;
        }

        private void Update()
        {
            UpdateSettings();
            Round.Update();
            if (Current != Page.None && UnityEngine.Input.GetKeyUp(KeyCode.Escape) && binding < 0 &&
                !consumeEscape && Time.frameCount > blockedFrame)
                Back();
            if (consumeEscape && UnityEngine.Input.GetKeyUp(KeyCode.Escape)) consumeEscape = false;
        }

        private void LateUpdate()
        {
            Round.LateUpdate();
        }

        private void OnApplicationQuit()
        {
            Round.Disconnect();
        }

        private void OnGUI()
        {
            if (Current == Page.None && !Home && !showFps && !Round.IsNetwork &&
                (notice == null || Time.realtimeSinceStartup >= noticeUntil)) return;
            LoadStyles();
            Matrix4x4 old = GUI.matrix;
            int depth = GUI.depth;
            GUI.depth = -900;
            if (Current != Page.None)
            {
                Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.04f, 0.09f, 0.14f, .82f));
                float scale = Mathf.Min(Screen.width / 1040f, Screen.height / 624f);
                GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 1000 * scale) / 2f,
                    (Screen.height - 600 * scale) / 2f, 0), Quaternion.identity, new Vector3(scale, scale, 1));
                Page page = Current;
                Frame(new Rect(0, 0, 1000, 600));
                Header(page);
                if (Current == page)
                {
                    switch (page)
                    {
                        case Page.Settings: DrawSettings(); break;
                        case Page.Pause: DrawPause(); break;
                        case Page.Lan: DrawLan(); break;
                        case Page.Library: DrawLibrary(); break;
                        case Page.Editor: DrawEditor(); break;
                        case Page.Result: DrawResult(); break;
                    }
                }
            }
            else if (Home)
            {
                Rect r = HomeButtons;
                float scale = r.width / 370;
                GUI.matrix = Matrix4x4.TRS(new Vector3(r.x, r.y, 0), Quaternion.identity,
                    new Vector3(scale, scale, 1));
                if (Button(new Rect(0, 0, 180, 46), T("LAN co-op", "Игра по сети"), false))
                    Open(Page.Lan);
                if (Button(new Rect(190, 0, 180, 46), T("My maps", "Мои карты"), false))
                    OpenLibrary(false);
            }
            GUI.matrix = old;
            if (showFps)
            {
                Rect r = new Rect(Screen.width - 89, 8, 81, 29);
                Fill(r, Ink);
                GUI.Label(r, Mathf.RoundToInt(fps) + " FPS", toolbar);
            }
            if (Current == Page.None && Round.IsNetwork && Round.InGame)
            {
                Rect r = new Rect(Screen.width - 236, 45, 228, 31);
                Fill(r, Ink);
                GUI.Label(r, Round.IsGuest ? T("LAN • Guest", "Сеть • Гость") : T("LAN • Host", "Сеть • Хост"), toolbar);
            }
            if (notice != null && Time.realtimeSinceStartup < noticeUntil)
            {
                float width = Mathf.Min(Screen.width - 20, small.CalcSize(new GUIContent(notice)).x + 28);
                Rect r = new Rect((Screen.width-width)/2, Screen.height-47, width, 34);
                Fill(r, Ink);
                GUI.Label(r, notice, toolbar);
            }
            GUI.depth = depth;
        }

        private void Header(Page page)
        {
            string title;
            switch (page)
            {
                case Page.Settings: title = T("Settings", "Настройки"); break;
                case Page.Pause: title = T("Pause", "Пауза"); break;
                case Page.Lan: title = T("LAN co-op", "Игра по сети"); break;
                case Page.Library: title = T("My maps", "Мои карты"); break;
                case Page.Editor: title = T("Map maker", "Редактор карт"); break;
                default: title = T("Mission report", "Итоги задания"); break;
            }
            Fill(new Rect(3, 3, 994, 67), Steel);
            Fill(new Rect(3, 70, 994, 2), Amber);
            for (int i = 0; i < 3; i++) Fill(new Rect(119 + i * 7, 24, 4, 25), Amber);
            GUI.Label(new Rect(152, 7, 832, 56), title, heading);
            if (Button(new Rect(15, 15, 87, 42), T("Back", "Назад"), false)) Back();
        }

        private void Back()
        {
            switch (Current)
            {
                case Page.Settings:
                    CancelDisplay();
                    binding = -1;
                    Open(SettingsBack);
                    break;
                case Page.Pause:
                    Round.Resume();
                    Open(Page.None);
                    break;
                case Page.Editor: CloseEditor(); break;
                case Page.Library: Open(lanLibrary ? Page.Lan : Page.None); break;
                case Page.Result: Round.Return(); break;
                case Page.Lan: Round.Disconnect(); Open(Page.None); break;
                default: Open(Page.None); break;
            }
        }

        private void LoadStyles()
        {
            if (white != null) return;
            white = Texture2D.whiteTexture;
            GUI.skin.settings.cursorColor = Color.white;
            Font font = null;
            foreach (Font asset in Resources.FindObjectsOfTypeAll(typeof(Font)))
            {
                string name = asset.name.ToLowerInvariant();
                if (name.Contains("arial") || name.Contains("arialbd")) { font = asset; break; }
            }
            heading = new GUIStyle(GUI.skin.label) { font = font, fontSize = 30, fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft };
            heading.normal.textColor = Amber;
            text = new GUIStyle(GUI.skin.label) { font = font, fontSize = 20, wordWrap = true,
                alignment = TextAnchor.MiddleLeft };
            text.normal.textColor = Paper;
            small = new GUIStyle(text) { fontSize = 15 };
            small.normal.textColor = Dim;
            toolbar = new GUIStyle(small) { alignment = TextAnchor.MiddleCenter };
            button = new GUIStyle(toolbar) { fontSize = 18, fontStyle = FontStyle.Bold, wordWrap = true };
            field = new GUIStyle(GUI.skin.textField) { font = font, fontSize = 20 };
            field.normal.textColor = field.focused.textColor = Paper;
            field.normal.background = field.hover.background = field.focused.background = null;
            field.padding = new RectOffset(10, 10, 9, 6);
        }

        private void Fill(Rect rect, Color color)
        {
            Color before = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, white);
            GUI.color = before;
        }

        private void Frame(Rect rect)
        {
            Fill(rect, Rim);
            Fill(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, rect.height - 4), Ink);
            Fill(new Rect(rect.x + 2, rect.y + 2, rect.width - 4, 2), Paper);
        }

        private bool Button(Rect rect, string label, bool selected)
        {
            bool hover = rect.Contains(Event.current.mousePosition) && GUI.enabled;
            Fill(rect, selected ? Amber : Rim);
            Fill(new Rect(rect.x + 2, rect.y + 2, rect.width-4, rect.height-4),
                 selected ? (hover ? (Color)new Color32(255, 224, 129, 255) : Amber) : hover ? Rim : Steel);
            button.normal.textColor = selected ? Ink : GUI.enabled ? Paper : Dim;
            button.hover.textColor = button.active.textColor = button.focused.textColor = button.normal.textColor;
            if (!GUI.Button(rect, label, button)) return false;
            Sounds.snd_ui_select.Play();
            return true;
        }

        private string Field(Rect r, string value, int length)
        {
            Frame(r);
            return GUI.TextField(r, value, length, field);
        }

        private void Write(float x, float y, float w, float h, string label)
        {
            GUI.Label(new Rect(x, y, w, h), label, text);
        }

        private void Caption(float x, float y, float w, float h, string label)
        {
            GUI.Label(new Rect(x, y, w, h), label, small);
        }

        private void DrawPause()
        {
            Write(66, 142, 865, 42, Round.Title);
            if (Round.IsNetwork) Caption(66, 190, 865, 40, T("The mission continues while this menu is open.",
                "Пока открыто меню, задание продолжается."));
            if (Button(new Rect(65, 250, 294, 53), T("Resume", "Продолжить"), true)) Back();
            if (Button(new Rect(65, 320, 294, 53), T("Settings", "Настройки"), false)) OpenSettings(Page.Pause);
            if (Round.InGame && !Round.IsGuest && Button(new Rect(65, 390, 294, 53), T("Retry mission", "Начать заново"), false))
                Round.Retry();
            if (Button(new Rect(65, 472, 294, 53), T("Return to menu", "Выйти в меню"), false))
                Round.Return();
        }

        private void DrawResult()
        {
            Write(66, 145, 865, 42, Round.Title);
            Write(66, 207, 860, 54, Round.Success ? T("Mission complete", "Задание выполнено") :
                T("Out of lives", "Жизни закончились"));
            Write(66, 270, 860, 44, T("Rescued  ", "Спасено  ") + Round.Rescued + " / " + Round.TotalVictims);
            if (!Round.IsGuest && Button(new Rect(66, 372, 286, 52), T("Retry mission", "Начать заново"), true))
                Round.Retry();
            if (Button(new Rect(66, 445, 286, 52), T("Return to menu", "Выйти в меню"), false))
                Round.Return();
        }
    }
}
