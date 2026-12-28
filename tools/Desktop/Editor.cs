using static DesktopText;
using System;
using System.Collections.Generic;
using UnityEngine;
using Keys = UnityEngine.Input;
using Piece = FireMap.Piece;

public sealed partial class FiremanDesktop
{
    static readonly string[] names ={"Блок","Платформа","Гидрант","Монета","Бомбардир","Ползун","Старт","Огонь",
        "Бегун","Паук","Метатель","Житель","Выход","Шипы","Портал","Подсказка","Питомец","Тайник","","Босс","Кнопка","Бак"};
    static readonly string[] namesEn = {"Block","Platform","Hydrant","Coin","Bomber","Crawler","Start","Fire",
        "Runner","Spider","Thrower","Survivor","Exit","Spikes","Portal","Hint","Pet","Secret","","Boss","Switch","Tank"};
    static readonly int[][] palette = { new[] { 6, 12, 11, 2, 3, 21, 7, 13, 16, 17 }, new[] { 1, 20, 14, 15, 5, 8, 9, 10, 4, 19 } };
    readonly List<byte[]> undo = new List<byte[]>(), redo = new List<byte[]>();
    Piece brush;
    int layer, sheet, zoom, lastX, lastY;
    float originX, originY;
    bool grid, drag, pan, erase, aiming;
    static readonly Rect canvas = new Rect(0, 82, 972, 535);
    static bool Ctrl =>
#if FIREMAN_MAC
        Keys.GetKey(KeyCode.LeftCommand) || Keys.GetKey(KeyCode.RightCommand) ||
#endif
        Keys.GetKey(KeyCode.LeftControl) || Keys.GetKey(KeyCode.RightControl);

    void CenterMap()
    {
        var start = map.Find(6);
        originX = start == null ? 40 : 155 - start.x * zoom;
        originY = start == null ? 40 : 340 - start.y * zoom;
    }
    void Remember()
    {
        if (undo.Count >= 50) undo.RemoveAt(0);
        undo.Add(map.Bytes());
        redo.Clear();
    }

    void History(List<byte[]> from, List<byte[]> to)
    {
        ClearSelection();
        if (from.Count == 0) return;
        to.Add(map.Bytes());
        map = FireMap.Parse(from[from.Count - 1]);
        from.RemoveAt(from.Count - 1);
        dirty = true;
    }

    void EditorKeys()
    {
        if (discard) return;
        if (Ctrl && Keys.GetKeyDown(KeyCode.S)) SaveMap();
        if (Ctrl && Keys.GetKeyDown(KeyCode.Z)) History(undo, redo);
        if (Ctrl && Keys.GetKeyDown(KeyCode.Y)) History(redo, undo);
        if (Keys.GetKeyDown(KeyCode.F5)) PlayMap(map, Page.Editor);
        if (GUIUtility.keyboardControl != 0) return;
        if (selected) SelectionKeys();
        if (Keys.GetKeyDown(KeyCode.Home)) CenterMap();
        if (Keys.GetKeyDown(KeyCode.G)) grid = !grid;
        if (Keys.GetKeyDown(KeyCode.E)) erase = true;
        if (Keys.GetKeyDown(KeyCode.B)) erase = false;
    }

    void EditorUI()
    {
        if (discard)
        {
            Panel(300, 191, 680, 346, L("Сохранить изменения?", "Save changes?"));
            if (Button(348, 305, 584, 61, L("Сохранить и выйти", "Save and exit"), true)) { SaveMap(); if (!dirty) Library(); }
            if (Button(348, 391, 278, 61, L("Не сохранять", "Discard"))) Library();
            if (Button(654, 391, 278, 61, L("Отмена", "Cancel"))) discard = false;
            return;
        }
        Fill(0, 0, 1280, 720, Navy);
        if (Button(12, 13, 64, 55, "<")) ExitEditor();
        var name = Field(90, 16, 334, current.title, 32);
        if (name != current.title) { dirty = true; current.title = name; }
        if (dirty) Label(426, 12, 29, 52, "*", 30, Gold);
        if (Button(460, 13, 76, 55, "< Z")) History(undo, redo);
        if (Button(544, 13, 76, 55, "Y >")) History(redo, undo);
        if (Button(637, 13, 185, 55, (English ? themesEn : themes)[world - 1], false, 21)) { world = world % 3 + 1; dirty = true; }
        if (Button(838, 13, 197, 55, L("Сохранить", "Save"), false, 22)) SaveMap();
        if (Button(1050, 13, 217, 55, coop ? L("Играть вдвоём", "Co-op") : L("Тест   F5", "Test   F5"), true, 22)) PlayMap(map, Page.Editor);
        DrawMap();
        Fill(972, 82, 308, 638, Steel);
        Label(982, 94, 288, 45, L("Кисть", "Brush"), 27, Gold);
        if (Button(990, 94, 55, 45, "–")) Zoom(new Vector2(486, 268), -4);
        if (Button(1205, 94, 55, 45, "+")) Zoom(new Vector2(486, 268), 4);
        string[] layers = { L("Блок", "Block"), L("Декор", "Scenery"), L("Стена", "Wall"), L("Объект", "Object") };
        for (int i = 0; i < 4; i++)
            if (Button(987 + i % 2 * 139, 151 + i / 2 * 56, 133, 49, layers[i], layer == i, 20))
            {
                layer = i;
                if (layer == 3 && brush.type == 0) brush = new Piece(6, 0, 0);
                if (layer != 3 && brush.type != 0) brush = new Piece(0, 0, 0) { tile = 7 };
                sheet = 0; erase = false;
            }
        if (Button(987, 266, 273, 48, L("Ластик   E", "Erase   E"), erase, 20)) erase = !erase;
        Label(980, 328, 290, 46, layer == 2 ? L("Невидимая стена", "Invisible wall") : brush.type == 0 ? L("Текстура ", "Texture ") + (brush.tile - 1) : (English ? namesEn : names)[brush.type], 24, Gold);
        Properties();
        Label(976, 553, 300, 35, L("Shift + ЛКМ выделяет", "Shift + left click to select"), 18, Gold);
        Label(976, 582, 300, 35, L("ПКМ стирает слой", "Right click to erase layer"), 17, Ice);
        Label(976, 611, 300, 35, L("Alt + ЛКМ берёт образец", "Alt + left click to sample"), 18, Ice);
        Label(976, 640, 300, 35, L("Колесо меняет масштаб", "Scroll to zoom"), 18, Ice);
        Label(976, 669, 300, 35, L("СКМ двигает карту", "Middle click to pan"), 18, Ice);
        PaletteUI();
    }

    int Step(string label, int v, int min, int max, int y, int stride = 1)
    {
        Label(1035, y, 180, 47, label + "  " + v, 19);
        if (Button(987, y, 45, 47, "–")) return v <= min ? max : v - stride;
        if (Button(1218, y, 45, 47, "+")) return v >= max ? min : v + stride;
        return v;
    }

    void Properties()
    {
        if (layer == 2) return;
        if (brush.type == 0 || brush.type == 13)
        {
            brush.angle = Step(L("Угол", "Angle"), brush.angle, 0, 270, 390, 90);
            brush.flip = Step(L("Отражение", "Flip"), brush.flip, 0, 3, 445);
        }
        if (brush.type == 1 || brush.type == 14)
        {
            bool platform = brush.type == 1;
            brush.a = Step(platform ? L("Сдвиг X", "Offset X") : L("Цель X", "Target X"), brush.a, -512, 512, 390);
            brush.b = Step(platform ? L("Сдвиг Y", "Offset Y") : L("Цель Y", "Target Y"), brush.b, -512, 512, 445);
            if (platform)
            {
                brush.tag = Step(L("Связь", "Link"), brush.tag, 0, 3000, 500, 100);
                brush.state = brush.tag == 0 ? 3 : 2;
            }
        }
        if (brush.type == 20) brush.tag = Step(L("Связь", "Link"), brush.tag, 0, 3000, 390, 100);
        if (brush.type == 14 && Button(987, 500, 273, 47, aiming ? L("Укажите клетку", "Pick a tile") : L("Выбрать цель", "Choose target"), aiming, 18)) aiming = !aiming;
        if (brush.type == 5) brush.a = Step(L("Путь", "Path"), brush.a, 0, 20, 390);
        if (brush.type == 15) brush.a = Step(L("Текст", "Text"), brush.a, 0, 23, 390);
        if (brush.type == 17) brush.a = Step(L("Номер", "Number"), brush.a, 0, 4, 390);
    }

    void PaletteUI()
    {
        if (layer == 2) { Label(0, 625, 972, 78, L("Синие границы обозначают твёрдые клетки", "Blue outlines mark solid tiles"), 22, Ice); return; }
        int pages = layer == 3 ? 2 : 11;
        if (Button(7, 635, 50, 61, "<")) sheet = (sheet + pages - 1) % pages;
        if (Button(913, 635, 50, 61, ">")) sheet = (sheet + 1) % pages;
        for (int i = 0; i < 10; i++)
        {
            int kind = layer == 3 ? palette[sheet][i] : 0;
            int tile = kind == 0 ? sheet * 10 + i + 1 : kind == 1 ? 59 : 1;
            if (tile > 109) continue;
            var item = new Piece(kind, 0, 0) { tile = tile, state = kind == 1 ? 3 : 0, a = kind == 1 ? 4 : 0, tag = kind == 20 ? 100 : 0 };
            int x = 66 + i * 84;
            bool selected = !erase && kind == brush.type && (kind != 0 || brush.tile == tile);
            Fill(x, 627, 80, 84, selected ? Gold : Steel);
            Fill(x + 3, 630, 74, 54, Navy);
            DrawPiece(item, x + 15, 632, 50);
            Label(x, 685, 80, 23, kind == 0 ? (tile - 1).ToString() : (English ? namesEn : names)[kind], kind == 0 ? 14 : (English ? namesEn : names)[kind].Length > 7 ? 11 : 13, selected ? Navy : Color.white);
            if (GUI.Button(new Rect(x, 627, 80, 84), GUIContent.none, GUIStyle.none))
            { brush = item; erase = false; GUIUtility.keyboardControl = 0; }
        }
    }

    void DrawPiece(Piece p, float x, float y, int z)
    {
        string icon = null;
        switch (p.type)
        {
            case 0: case 1: icon = "decor" + (p.tile - 1); break;
            case 2: icon = "Fire_Hydrant_ld"; break;
            case 3: icon = "coin02"; break;
            case 6: icon = "Home_02_Play"; break;
            case 7: icon = "Flamme01"; break;
            case 11: icon = "Pnj1"; break;
            case 12: icon = "Exit" + world; break;
            case 13: icon = "decor" + (world == 1 ? 60 : world == 2 ? 61 : 80); break;
            case 14: icon = "Teleporter" + world; break;
            case 16: icon = "PetHead01"; break;
            case 17: icon = "objetCache_" + world + "_" + p.a; break;
            case 20: icon = "switch_off"; break;
            case 21: icon = "Jetpack1"; break;
        }
        if (Ev.type != EventType.Repaint) return;
        var old = GUI.matrix;
        var center = new Vector2(x + z * .5f, y + z * .5f);
        if (p.angle != 0) GUIUtility.RotateAroundPivot(p.angle, center);
        if (p.flip != 0) GUIUtility.ScaleAroundPivot(new Vector2((p.flip & 1) != 0 ? -1 : 1, (p.flip & 2) != 0 ? -1 : 1), center);
        if (!SpineIcon(p.type, x, y, z) && (icon == null || !Icon(icon, x, y, z, z)))
        {
            Fill(x + 1, y + 1, z - 2, z - 2, new Color32(167, 49, 33, 255));
            Label(x, y, z, z, (English ? namesEn : names)[p.type].Substring(0, 2), Mathf.Max(9, z / 3));
        }
        GUI.matrix = old;
    }

    // Draw the same attachments Fireman uses for the in-game actors.
    bool SpineIcon(int kind, float x, float y, float size)
    {
        string body, eyes = null;
        switch (kind)
        {
            case 4: case 19: body = "Mob4_Base"; eyes = "Mob4_Face"; break;
            case 5: body = "Body1"; eyes = "Eyes_opened"; break;
            case 6: body = "Fireman_Helmet0"; break;
            case 8: body = "Base"; eyes = "Eyes1"; break;
            case 9: body = "Mob6_Base"; eyes = "Mob6_Eyes"; break;
            case 10: body = "Mob5_Base"; eyes = "Mob5_Eyes1"; break;
            case 15: body = "Talky_02_Base"; eyes = "Talky_03_Eyes"; break;
            case 21: body = "tank02"; break;
            default: return false;
        }
        var atlas = SpineData.Instance.dataFireman.atlasAsset;
        if (!Attachment(atlas, body, x, y, size)) return false;
        if (eyes != null) Attachment(atlas, eyes, x + size * .22f, y + size * .21f, size * .59f);
        return true;
    }
    static bool Attachment(AtlasAsset atlas, string part, float x, float y, float size)
    {
        var r = atlas.GetAtlas().FindRegion(part);
        if (r == null) return false;
        float ratio = size / Math.Max(r.width, r.height);
        var area = new Rect(x + (size - r.width * ratio) / 2, y + (size - r.height * ratio) / 2, r.width * ratio, r.height * ratio);
        GUI.DrawTextureWithTexCoords(area, atlas.material.mainTexture, new Rect(r.u, 1 - r.v2, r.u2 - r.u, r.v2 - r.v));
        return true;
    }

    void DrawMap()
    {
        var mouse = Ev.mousePosition - new Vector2(canvas.x, canvas.y);
        int col = Mathf.FloorToInt((mouse.x - originX) / zoom);
        int row = Mathf.FloorToInt((mouse.y - originY) / zoom);
        if (canvas.Contains(Ev.mousePosition)) MapInput(mouse, col, row);
        if (Ev.rawType == EventType.MouseUp) drag = pan = selecting = false;
        GUI.BeginGroup(canvas);
        string bg = "Textures/Bg_" + cards[world - 1];
        if (background == null || background.name != "Bg_" + cards[world - 1]) background = Resources.Load(bg) as Texture;
        if (background != null) GUI.DrawTexture(new Rect(0, 0, 972, 535), background, ScaleMode.ScaleAndCrop);
        Fill(0, 0, 972, 535, new Color(.04f, .13f, .19f, .59f));
        if (grid)
        {
            var c = new Color(1, 1, 1, .16f);
            for (float x = originX % zoom; x < 972; x += zoom) Fill(x, 0, 1, 535, c);
            for (float y = originY % zoom; y < 535; y += zoom) Fill(0, y, 972, 1, c);
        }
        for (int pass = 0; pass < 2; pass++)
            foreach (var p in map.pieces)
            {
                if ((p.type == 0) != (pass == 0)) continue;
                float x = originX + (p.x + p.ox / 50f) * zoom, y = originY + (p.y + p.oy / 50f) * zoom;
                if (x < -zoom || y < -zoom || x > 972 || y > 535) continue;
                DrawPiece(p, x, y, zoom);
            }
        foreach (var w in map.walls)
        {
            float x = originX + w.x * zoom, y = originY + w.y * zoom, width = (w.right - w.x) * zoom;
            Fill(x, y, width, 2, Ice);
            Fill(x, y, width, (w.bottom - w.y) * zoom, new Color(.1f, .7f, 1, layer == 2 ? .4f : .09f));
        }
        if (mouse.x >= 0 && mouse.x < 972 && mouse.y >= 0 && mouse.y < 535)
            Fill(originX + col * zoom, originY + row * zoom, zoom, zoom, erase ? new Color(1, 0, 0, .55f) : new Color(1, 1, .3f, .4f));
        Fill(0, 0, 218, 34, Navy);
        Label(0, 0, 218, 34, "X " + col + "    Y " + row + "     " + zoom * 100 / 40 + "%", 17, Ice);
        DrawSelection(col, row);
        GUI.EndGroup();
    }
    Texture background;

    void Zoom(Vector2 anchor, int step)
    {
        int z = Mathf.Clamp(zoom + step, 12, 84);
        originX = anchor.x - (anchor.x - originX) * z / zoom;
        originY = anchor.y - (anchor.y - originY) * z / zoom;
        zoom = z;
    }

    void MapInput(Vector2 mouse, int x, int y)
    {
        if (Ev.type == EventType.ScrollWheel)
        {
            if (Ev.delta.y != 0) Zoom(mouse, Ev.delta.y < 0 ? 4 : -4);
            Ev.Use(); return;
        }
        if (SelectionInput(x, y)) return;
        if (Ev.type == EventType.MouseDown)
        {
            GUIUtility.keyboardControl = 0;
            if (aiming && brush.type == 14)
            {
                brush.a = Mathf.Clamp(x, -512, 512); brush.b = Mathf.Clamp(y, -512, 512); aiming = false;
                Ev.Use(); return;
            }
            pan = Ev.button == 2 || Keys.GetKey(KeyCode.Space);
            if (Ev.alt)
            {
                var found = map.pieces.Find(p => p.x == x && p.y == y && p.type != 0) ?? map.pieces.Find(p => p.x == x && p.y == y);
                if (found != null)
                {
                    brush = found.Copy(); layer = brush.type != 0 ? 3 : map.Solid(x, y) ? 0 : 1;
                    sheet = layer == 3 ? (Array.IndexOf(palette[0], brush.type) >= 0 ? 0 : 1) : (brush.tile - 1) / 10;
                    erase = false;
                }
                Ev.Use(); return;
            }
            drag = !pan;
            lastX = x; lastY = y;
            if (drag)
            {
                Remember();
            }
        }
        if (Ev.type != EventType.MouseDown && Ev.type != EventType.MouseDrag) return;
        if (pan) { originX += Ev.delta.x; originY += Ev.delta.y; }
        else if (drag)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(x - lastX), Math.Abs(y - lastY)));
            for (int i = 1; drag && i <= steps; i++) Paint(lastX + (x - lastX) * i / steps, lastY + (y - lastY) * i / steps, erase || Ev.button == 1);
            lastX = x; lastY = y;
        }
        Ev.Use();
    }

    void HistoryAfterOverflow()
    {
        map = FireMap.Parse(undo[undo.Count - 1]);
        undo.RemoveAt(undo.Count - 1);
        drag = false;
        Notify(L("Слишком много отдельных стен", "Too many separate walls"));
    }

    void Paint(int x, int y, bool clear)
    {
        if (Math.Abs(x) > 512 || Math.Abs(y) > 512) return;
        bool wallLimit = map.walls.Count > FireMap.MaxCount - 5 && (layer == 0 || layer == 2);
        if (!clear && (wallLimit || map.pieces.Count >= FireMap.MaxCount))
        { Notify(L("Достигнут лимит карты", "Map size limit reached")); return; }
        dirty = true;
        if (layer == 0 || layer == 2)
        {
            map.WallAt(x, y, !clear);
            if (map.walls.Count > FireMap.MaxCount)
            {
                HistoryAfterOverflow();
                return;
            }
        }
        if (layer == 2) return;
        bool unique = brush.type == 6 || brush.type == 12;
        map.pieces.RemoveAll(p => p.x == x && p.y == y && (p.type != 0) == (layer == 3) || !clear && unique && p.type == brush.type);
        if (clear) return;
        var piece = brush.Copy();
        piece.x = x; piece.y = y;
        map.pieces.Add(piece);
    }
}
