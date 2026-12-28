using static DesktopText;
using UnityEngine;
using System;
using System.Collections.Generic;
using Keys = UnityEngine.Input;

public sealed partial class FiremanDesktop
{
    readonly Dictionary<string, UIAtlas> art = new Dictionary<string, UIAtlas>();
    static readonly Color Navy = new Color32(17, 39, 57, 255), Steel = new Color32(41, 77, 99, 255),
        Gold = new Color32(255, 195, 33, 255), Ice = new Color32(177, 221, 237, 255);
    static readonly string[] themes = { "Джунгли", "Пустыня", "Горы" };
    static readonly string[] themesEn = { "Jungle", "Desert", "Mountains" };
    static readonly string[] cards = { "Jungle", "Desert", "Mountain" };
    GUIStyle text, field;
    bool copying;
    static Event Ev => Event.current;

    void Register(UIAtlas atlas)
    {
        if (atlas == null || atlas.texture == null) return;
        foreach (UIAtlas.Sprite s in atlas.spriteList) art[s.name] = atlas;
    }

    bool Icon(string name, float x, float y, float w, float h)
    {
        UIAtlas atlas;
        if (!art.TryGetValue(name, out atlas) || atlas == null || atlas.texture == null) return false;
        if (Ev.type == EventType.Repaint)
        {
            var r = atlas.GetSprite(name).outer;
            var t = atlas.texture;
            if (atlas.coordinates == UIAtlas.Coordinates.Pixels)
                r = new Rect(r.x / t.width, 1 - r.yMax / t.height, r.width / t.width, r.height / t.height);
            GUI.DrawTextureWithTexCoords(new Rect(x, y, w, h), t, r);
        }
        return true;
    }

    static void Fill(float x, float y, float w, float h, Color color)
    {
        if (Ev.type != EventType.Repaint) return;
        GUI.color = color;
        GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void Label(float x, float y, float w, float h, string caption, int size = 22, Color? color = null)
    {
        if (Ev.type != EventType.Repaint) return;
        var tint = color ?? Color.white;
        if ((size >= 25 || caption == "English" || caption == "Русский") &&
            GameTitle(x, y, w, h, caption, size, tint == Navy ? Color.white : tint)) return;
        text.fontSize = size;
        text.normal.textColor = tint;
        var content = new GUIContent(caption);
        float width = text.CalcSize(content).x;
        if (width > w - 6) text.fontSize = Mathf.Max(9, Mathf.FloorToInt(size * (w - 6) / width));
        GUI.Label(new Rect(x, y, w, h), content, text);
    }

    string Field(float x, float y, float w, string value, int limit)
    {
        Fill(x, y, w, 50, Ice);
        Fill(x + 2, y + 2, w - 4, 46, Navy);
        return GUI.TextField(new Rect(x + 6, y + 2, w - 12, 46), value, limit, field);
    }

    bool Button(float x, float y, float w, float h, string title, bool active = false, int size = 23, string icon = null)
    {
        var rect = new Rect(x, y, w, h);
        bool hot = rect.Contains(Ev.mousePosition);
        const string bg = "Shop_Button_Gris";
        if (active || hot) GUI.color = hot ? new Color(1.45f, 1f, .44f) : new Color(1.4f, .83f, .13f);
        if (!Icon(bg, x, y, w, h)) Fill(x, y, w, h, hot || active ? Gold : Ice);
        GUI.color = Color.white;
        if (icon != null) { Icon(icon, x + 23, y + 10, h - 20, h - 20); x += h - 6; w -= h + 4; }
        Label(x, y - 1, w, h, title, size, Navy);
        if (!GUI.Button(rect, GUIContent.none, GUIStyle.none)) return false;
        Sounds.snd_ui_select.Play();
        return true;
    }

    void Panel(int x, int y, int w, int h, string title)
    {
        Fill(x - 4, y - 4, w + 8, h + 12, new Color(0, 0, 0, .5f));
        Fill(x, y, w, h, Ice);
        Fill(x + 3, y + 3, w - 6, h - 6, Navy);
        Fill(x + 3, y + 3, w - 6, 71, Steel);
        Fill(x + 3, y + 74, w - 6, 5, Gold);
        Icon("Home_02_Play", x + 18, y + 5, 51, 64);
        Label(x + 74, y + 2, w - 148, 70, title, 33, Gold);
        if (page != Page.Result && Button(x + w - 68, y + 12, 52, 50, "×", false, 34)) Back();
    }

    void OnGUI()
    {
        if (loading || Vars == null) return;
        if (text == null)
        {
            text = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                font = fallback == null ? GUI.skin.font : fallback.dynamicFont,
                fontStyle = FontStyle.Bold,
                clipping = TextClipping.Clip,
                wordWrap = false,
                richText = false,
                padding = new RectOffset()
            };
            field = new GUIStyle(text) { fontSize = 23 };
            field.normal.textColor = field.focused.textColor = Color.white;
        }
        float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        float dx = (Screen.width / scale - 1280) / 2, dy = (Screen.height / scale - 720) / 2;
        GUI.matrix = Matrix4x4.TRS(new Vector3(dx * scale, dy * scale), Quaternion.identity, new Vector3(scale, scale, 1));
        GUI.depth = -500;
        if (page != Page.None)
        {
            Fill(-dx, -dy, 1280 + 2 * dx, 720 + 2 * dy, new Color(.01f, .04f, .09f, .79f));
            if (Ev.type == EventType.KeyDown && Ev.keyCode == KeyCode.Escape && binding < 0 && releaseFrame < Time.frameCount)
            {
                Ev.Use();
                Back();
                return;
            }
        }
        switch (page)
        {
            case Page.None:
                if (AtHome)
                {
                    if (Button(125, 596, 324, 78, L("Играть вдвоём", "Co-op"), true, 26, "Pnj1")) Show(Page.Lobby);
                    if (Button(478, 596, 324, 78, L("Мои уровни", "My levels"), false, 26, "LevelSelector_02_Post-it2")) Library();
                    if (Button(831, 596, 324, 78, L("Настройки", "Settings"), false, 26, "Button_Options")) OpenSettings();
                }
                if (Game != null && Game.Status == GameManager.PAUSED && !playing &&
                    Button(968, 28, 280, 64, L("Настройки", "Settings"), false, 23, "Button_Options")) OpenSettings();
                if (playing && Game != null && coop && Game.Status == GameManager.RUNNING) TeamHud();
                break;
            case Page.Settings: SettingsUI(); break;
            case Page.Lobby: LobbyUI(); break;
            case Page.Wardrobe: WardrobeUI(); break;
            case Page.Levels: LevelsUI(); break;
            case Page.Library: LibraryUI(); break;
            case Page.Editor: EditorUI(); break;
            default: RoundUI(); break;
        }
        if (showFps) Label(0, 0, 110, 32, Mathf.RoundToInt(fps) + " FPS", 17, Gold);
        if (showFps && playing && link != null && !loading && !waiting && page == Page.None)
        {
            string channel = link.UdpActive(Now) ? "UDP" : "TCP";
            if (Guest && lastTimed > 0) channel += "  " + Mathf.RoundToInt(roundTrip * 1000) + L(" мс", " ms");
            Label(110, 0, 154, 32, channel, 17, Ice);
        }
        if (Now < noticeEnd)
        {
            Fill(190, 645, 900, 55, Steel);
            Label(190, 645, 900, 55, notice, 21, Gold);
        }
    }

    void LevelsUI()
    {
        Panel(117, 46, 1046, 628, copying ? L("Копия из кампании", "Copy from campaign") : L("Кампания вдвоём", "Co-op campaign"));
        for (int i = 0; i < 3; i++)
        {
            float x = 165 + 322 * i;
            Icon("PostalCard_" + cards[i], x + 65, 143, 180, 110);
            if (Button(x, 255, 303, 55, (English ? themesEn : themes)[i], world == i + 1)) world = i + 1;
        }
        for (int i = 0; i < 24; i++)
        {
            int n = i + 1;
            int x = 171 + 119 * (i % 8), y = 330 + 94 * (i / 8);
            bool open = copying || (n <= 18 ? Vars.getProgression() >= world * 1000 + n :
                Vars.getObjetShopStep("extralevel" + world) == 1 || n < 24 && Vars.getObjetCache(world, n - 19));
            if (!open) { Icon("Padlock", x + 23, y + 12, 52, 54); continue; }
            if (Button(x, y, 101, 73, n.ToString(), n == 1, 28))
            {
                if (copying) CopyMap(n);
                else Launch(world, n, null, Page.Levels);
            }
        }
        Label(130, 615, 1020, 38, copying ? L("Оригинал останется в кампании", "The original level stays in the campaign") : L("Доступны уровни, открытые у ведущего", "Levels unlocked by the host are available"), 20, Ice);
    }
}
