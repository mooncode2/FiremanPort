using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FiremanDesktop
{
    internal sealed partial class DeskUi
    {
        private static readonly byte[] Actors = { 6, 12, 11, 7, 2, 21, 3, 13, 14, 8, 5, 4, 10, 9 };
        private readonly List<FireMap.Cell[]> undo = new List<FireMap.Cell[]>();
        private readonly List<FireMap.Cell[]> redo = new List<FireMap.Cell[]>();
        private readonly UIAtlas[] decor = new UIAtlas[3];
        private readonly Texture2D[] backgrounds = new Texture2D[3];
        private readonly Dictionary<string, UIAtlas> atlasBySprite = new Dictionary<string, UIAtlas>();
        private static readonly Rect Canvas = new Rect(18, 135, 720, 394);
        private List<FireMap> library;
        private bool lanLibrary, dirty, askDiscard, painting, collision, pan;
        private int libraryPage, palettePage, tool, lastCell = -1, teleport = -1, brushTile, brushActor;
        private byte rotation;
        private float zoom = 27;
        private Vector2 camera;
        private FireMap edit;
        private string draftName = "";

        internal void OpenLibrary(bool network)
        {
            lanLibrary = network;
            libraryPage = 0;
            ReloadMaps();
            Open(Page.Library);
        }

        internal void ReturnEditor()
        {
            Open(Page.Editor);
        }

        private void ReloadMaps()
        {
            try { library = FireMap.Library(); }
            catch (IOException) { MapIoError(); }
            catch (UnauthorizedAccessException) { MapIoError(); }
            if (library == null) library = new List<FireMap>();
        }

        private void DrawLibrary()
        {
            Write(34, 95, 525, 43, T("Saved maps", "Сохранённые карты"));
            if (!lanLibrary && Button(new Rect(694, 94, 270, 43), T("New map", "Новая карта"), true))
            {
                OpenEditor(FireMap.Create(T("New mission", "Новое задание")), true);
                return;
            }
            const int perPage = 6;
            if (library.Count == 0)
                Caption(36, 164, 897, 59, T("Your saved maps will appear here.", "Здесь появятся сохранённые карты."));
            for (int i = 0; i < perPage && i + libraryPage * perPage < library.Count; i++)
            {
                FireMap map = library[i + libraryPage * perPage];
                int y = 148 + i * 61;
                Fill(new Rect(31, y, 933, 53), Steel);
                Write(48, y, 482, 53, map.Name);
                if (!lanLibrary && Button(new Rect(555, y+6, 134, 41), T("Edit", "Править"), false))
                {
                    OpenEditor(map, false);
                    return;
                }
                if (Button(new Rect(700, y+6, 244, 41), lanLibrary ? T("Launch together", "Играть вдвоём") :
                    T("Play", "Играть"), true))
                {
                    if (CheckMap(map))
                    {
                        if (lanLibrary) Round.HostStart(map.Theme, 1, map);
                        else Round.Test(map, Page.Library);
                    }
                    return;
                }
            }
            if (Button(new Rect(34, 526, 51, 42), "‹", false) && libraryPage > 0) libraryPage--;
            if (Button(new Rect(147, 526, 51, 42), "›", false) && (libraryPage + 1) * perPage < library.Count) libraryPage++;
            GUI.Label(new Rect(86, 526, 60, 42), (libraryPage + 1).ToString(), toolbar);
            if (Button(new Rect(222, 526, 192, 42), T("Refresh", "Обновить"), false))
            {
                libraryPage = 0;
                ReloadMaps();
            }
            if (Button(new Rect(696, 526, 268, 42), T("Open maps folder", "Открыть папку карт"), false))
            {
                try
                {
                    Directory.CreateDirectory(FireMap.Folder);
                    Application.OpenURL(new Uri(FireMap.Folder + Path.DirectorySeparatorChar).AbsoluteUri);
                }
                catch (IOException) { MapIoError(); }
                catch (UnauthorizedAccessException) { MapIoError(); }
            }
        }

        private void OpenEditor(FireMap map, bool unsaved)
        {
            edit = map;
            draftName = map.Name;
            dirty = unsaved;
            askDiscard = false;
            undo.Clear();
            redo.Clear();
            tool = 0;
            brushTile = 0;
            brushActor = 0;
            palettePage = 0;
            rotation = 0;
            collision = true;
            camera = new Vector2(-2, 0);
            zoom = 27;
            for (int i = 0; i < map.Cells.Length; i++)
                if (map.Cells[i].Actor == FireMap.Spawn)
                {
                    camera = new Vector2(FireMap.X(i) - 4, FireMap.Y(i) - 10);
                    break;
                }
            pan = painting = false;
            teleport = -1;
            CacheMapArt();
            Open(Page.Editor);
        }

        private void CacheMapArt()
        {
            string[] atlas = { "AtlasDecor", "AtlasDecor2", "AtlasDecor3" };
            string[] bg = { "Bg_Jungle", "Bg_Desert", "Bg_Mountain" };
            for (int i = 0; i < 3; i++)
            {
                if (decor[i] == null) decor[i] = Resources.Load("Atlas/" + atlas[i], typeof(UIAtlas)) as UIAtlas;
                if (backgrounds[i] == null) backgrounds[i] = Resources.Load("Textures/" + bg[i], typeof(Texture2D)) as Texture2D;
            }
            atlasBySprite.Clear();
            foreach (UIAtlas source in Resources.FindObjectsOfTypeAll(typeof(UIAtlas)))
            {
                if (source.spriteList == null) continue;
                foreach (UIAtlas.Sprite sprite in source.spriteList)
                    if (sprite != null && !string.IsNullOrEmpty(sprite.name) && !atlasBySprite.ContainsKey(sprite.name))
                        atlasBySprite.Add(sprite.name, source);
            }
        }

        private void CloseEditor()
        {
            if (askDiscard) { askDiscard = false; return; }
            if (dirty) { askDiscard = true; return; }
            OpenLibrary(lanLibrary);
        }

        private void DrawEditor()
        {
            if (askDiscard)
            {
                Write(46, 140, 860, 66, T("Save changes before leaving?", "Сохранить изменения перед выходом?"));
                if (Button(new Rect(46, 232, 243, 48), T("Save and close", "Сохранить и выйти"), true) && SaveMap())
                    OpenLibrary(lanLibrary);
                if (Button(new Rect(303, 232, 243, 48), T("Discard changes", "Выйти без сохранения"), false))
                    OpenLibrary(lanLibrary);
                if (Button(new Rect(560, 232, 243, 48), T("Keep editing", "Продолжить правку"), false))
                    askDiscard = false;
                return;
            }
            GUI.SetNextControlName("mapName");
            string name = Field(new Rect(18, 85, 279, 39), draftName, 48);
            if (name != draftName) { draftName = name; dirty = true; }
            string[] themes = { T("Jungle", "Джунгли"), T("Desert", "Пустыня"), T("Mountains", "Горы") };
            if (Button(new Rect(305, 85, 142, 39), themes[edit.Theme-1], false))
            {
                edit.Theme = edit.Theme % 3 + 1;
                dirty = true;
            }
            if (Button(new Rect(465, 85, 135, 39), T("Save", "Сохранить") + (dirty ? " *" : ""), false)) SaveMap();
            if (Button(new Rect(608, 85, 130, 39), T("Test", "Тест"), true) && CheckMap(edit))
            {
                Round.Test(edit, Page.Editor);
                return;
            }
            DrawCanvas();
            DrawPalette();
            if (Button(new Rect(18, 545, 94, 36), T("Undo", "Отмена"), false)) History(undo, redo);
            if (Button(new Rect(120, 545, 94, 36), T("Redo", "Повтор"), false)) History(redo, undo);
            string hint = teleport >= 0 ? T("Click the teleport destination", "Укажите точку назначения телепорта") :
                T("Left paint · Right erase · Middle pan · Wheel zoom", "ЛКМ рисовать · ПКМ стереть · СКМ сдвиг · Колесо масштаб");
            Caption(229, 540, 750, 44, hint);
        }

        private bool SaveMap()
        {
            string name = FireMap.CleanName(draftName);
            if (name == "" || Array.Exists(name.ToCharArray(), FireMap.IsControl))
            {
                Notify(T("Enter a map name.", "Укажите название карты."));
                return false;
            }
            try
            {
                edit.Name = name;
                edit.Save();
                dirty = false;
                Notify(T("Map saved", "Карта сохранена"));
                return true;
            }
            catch (IOException) { MapIoError(); return false; }
            catch (UnauthorizedAccessException) { MapIoError(); return false; }
        }

        private void MapIoError() { Notify(T("Cannot access the maps folder.", "Нет доступа к папке карт.")); }

        internal bool CheckMap(FireMap map)
        {
            string failure = map.Validate();
            if (failure == null) return true;
            Notify(failure == "markers" ? T("Place one spawn and one exit.", "Поставьте одну точку старта и один выход.") :
                failure == "solid" ? T("Move objects out of solid cells.", "Уберите объекты из твёрдых клеток.") :
                T("A map supports up to three survivors and 4096 occupied cells.",
                  "На карте может быть до трёх пострадавших и 4096 занятых клеток."));
            return false;
        }

        private void DrawCanvas()
        {
            Event e = Event.current;
            Vector2 relative = e.mousePosition - Canvas.position;
            if (e.type == EventType.MouseUp)
            {
                painting = pan = false;
                lastCell = -1;
            }
            if (Canvas.Contains(e.mousePosition))
            {
                int index = FireMap.Index(Mathf.FloorToInt(relative.x / zoom + camera.x),
                    Mathf.FloorToInt(relative.y / zoom + camera.y));
                if (e.type == EventType.ScrollWheel)
                {
                    Vector2 anchor = camera + relative / zoom;
                    zoom = Mathf.Clamp(zoom * (e.delta.y > 0 ? .87f : 1.15f), 12, 62);
                    camera = anchor - relative / zoom;
                    e.Use();
                }
                else if (e.type == EventType.MouseDown)
                {
                    GUI.FocusControl("");
                    if (e.button == 2 || (e.button == 0 && e.alt)) pan = true;
                    else if (index >= 0 && (e.button == 0 || e.button == 1))
                    {
                        if (teleport >= 0)
                        {
                            if (e.button == 0)
                            {
                                Snapshot();
                                edit.Cells[teleport].TargetX = (short)FireMap.X(index);
                                edit.Cells[teleport].TargetY = (short)FireMap.Y(index);
                            }
                            teleport = -1;
                        }
                        else
                        {
                            Snapshot();
                            painting = true;
                            Paint(index, e.button == 1);
                        }
                    }
                    e.Use();
                }
                else if (e.type == EventType.MouseDrag && (pan || painting))
                {
                    if (pan) camera -= e.delta / zoom;
                    else if (index >= 0 && teleport < 0) PaintLine(lastCell, index, e.button == 1);
                    e.Use();
                }
            }
            camera.x = Mathf.Clamp(camera.x, FireMap.MinX - 4, FireMap.MinX + FireMap.Width - 6);
            camera.y = Mathf.Clamp(camera.y, FireMap.MinY - 4, FireMap.MinY + FireMap.Height - 6);
            if ((e.control || e.command) && e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() != "mapName")
            {
                if (e.keyCode == KeyCode.S) { SaveMap(); e.Use(); }
                if (e.keyCode == KeyCode.Z) { if (e.shift) History(redo, undo); else History(undo, redo); e.Use(); }
                if (e.keyCode == KeyCode.Y) { History(redo, undo); e.Use(); }
            }
            if (e.type != EventType.Repaint) return;
            GUI.BeginGroup(Canvas);
            Rect area = new Rect(0, 0, Canvas.width, Canvas.height);
            Fill(area, Ink);
            Texture2D background = backgrounds[edit.Theme - 1];
            if (background != null) GUI.DrawTexture(area, background, ScaleMode.ScaleAndCrop);
            Fill(area, new Color(.05f, .10f, .15f, .38f));
            int left = Mathf.Max(FireMap.MinX, Mathf.FloorToInt(camera.x));
            int right = Mathf.Min(FireMap.MinX + FireMap.Width, Mathf.CeilToInt(camera.x + Canvas.width / zoom));
            int top = Mathf.Max(FireMap.MinY, Mathf.FloorToInt(camera.y));
            int bottom = Mathf.Min(FireMap.MinY + FireMap.Height, Mathf.CeilToInt(camera.y + Canvas.height / zoom));
            for (int y = top; y < bottom; y++)
                for (int x = left; x < right; x++)
                {
                    Rect r = CellRect(x, y);
                    FireMap.Cell cell = edit.Cells[FireMap.Index(x, y)];
                    if (cell.Tile != FireMap.Empty) DrawTile(r, cell.Tile, cell.Rotation);
                    if (cell.Solid)
                        Fill(new Rect(r.x, r.yMax - 3, r.width, 3), new Color(.99f, .78f, .24f, .8f));
                    if (cell.Actor != FireMap.Empty)
                        DrawActor(r, cell.Actor);
                    Fill(new Rect(r.x, r.y, r.width, 1), new Color(.78f, .89f, .97f, .23f));
                    Fill(new Rect(r.x, r.y, 1, r.height), new Color(.78f, .89f, .97f, .23f));
                    if (r.Contains(relative))
                        Fill(r, new Color(1, .88f, .32f, .22f));
                }
            if (teleport >= 0)
            {
                Rect start = CellRect(FireMap.X(teleport), FireMap.Y(teleport));
                Fill(new Rect(start.x, start.y, start.width, 4), Amber);
            }
            GUI.EndGroup();
        }

        private Rect CellRect(int x, int y)
        {
            return new Rect((x-camera.x)*zoom, (y-camera.y)*zoom, zoom, zoom);
        }

        private void DrawPalette()
        {
            Fill(new Rect(752, 85, 230, 444), Steel);
            string[] tools = { T("Tiles", "Плитки"), T("Objects", "Объекты"), T("Solid", "Стены") };
            for (int i = 0; i < tools.Length; i++)
                if (Button(new Rect(755 + i * 75, 90, 73, 38), tools[i], tool == i))
                {
                    tool = i;
                    palettePage = 0;
                    teleport = -1;
                }
            if (tool == 2)
            {
                Caption(766, 150, 198, 114, T("Paint invisible collision. Amber edges show solid cells.",
                    "Рисуйте невидимые коллизии. Жёлтая кромка отмечает твёрдую клетку."));
                return;
            }
            int columns = tool == 0 ? 4 : 3;
            int count = tool == 0 ? 109 : Actors.Length;
            int slots = tool == 0 ? 24 : 15;
            for (int i = 0; i < slots && i + palettePage * slots < count; i++)
            {
                int item = i + palettePage * slots;
                int size = tool == 0 ? 53 : 72;
                Rect r = new Rect(758 + (i % columns) * (size + 2), 144 + (i / columns) * 45, size, 43);
                bool active = tool == 0 ? item == brushTile : item == brushActor;
                string tip = tool == 0 ? T("Tile ", "Плитка ") + (item + 1) : ActorName(Actors[item]);
                if (Button(r, "", active))
                {
                    if (tool == 0) brushTile = item;
                    else brushActor = item;
                }
                Rect picture = new Rect(r.x+4, r.y+3, r.width-8, r.height-6);
                if (tool == 0) DrawTile(picture, item, 0);
                else DrawActor(picture, Actors[item]);
                if (r.Contains(Event.current.mousePosition))
                    Caption(765, 486, 207, 34, tip);
            }
            if (tool == 0)
            {
                if (Button(new Rect(758, 423, 48, 36), "‹", false)) palettePage = (palettePage + 4) % 5;
                GUI.Label(new Rect(809, 423, 112, 36), (palettePage + 1) + " / 5", toolbar);
                if (Button(new Rect(927, 423, 48, 36), "›", false)) palettePage = (palettePage + 1) % 5;
                if (Button(new Rect(758, 465, 107, 36), T("Solid", "Твёрдая"), collision)) collision = !collision;
                if (Button(new Rect(871, 465, 104, 36), "↻ " + (rotation * 90) + "°", false)) rotation = (byte)((rotation+1)%4);
            }
            else
            {
                Caption(765, 423, 206, 47, ActorName(Actors[brushActor]));
            }
        }

        private void PaintLine(int from, int to, bool erase)
        {
            if (from < 0) { Paint(to, erase); return; }
            int x = FireMap.X(from), y = FireMap.Y(from);
            int dx = FireMap.X(to) - x, dy = FireMap.Y(to) - y;
            int steps = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
            if (steps == 0) return;
            for (int i = 1; i <= steps; i++)
                Paint(FireMap.Index(x + Mathf.RoundToInt(dx * (i / (float)steps)),
                    y + Mathf.RoundToInt(dy * (i / (float)steps))), erase);
        }

        private void Paint(int index, bool erase)
        {
            if (index < 0 || index == lastCell) return;
            lastCell = index;
            FireMap.Cell cell = edit.Cells[index];
            if (tool == 0)
            {
                cell.Tile = erase ? FireMap.Empty : (byte)brushTile;
                cell.Rotation = rotation;
                cell.Solid = !erase && collision && cell.Actor == FireMap.Empty;
            }
            else if (tool == 2) cell.Solid = !erase && cell.Actor == FireMap.Empty;
            else
            {
                byte actor = Actors[brushActor];
                if (!erase && (actor == FireMap.Spawn || actor == FireMap.Exit))
                    for (int i = 0; i < edit.Cells.Length; i++)
                        if (edit.Cells[i].Actor == actor) edit.Cells[i].Actor = FireMap.Empty;
                cell.Actor = erase ? FireMap.Empty : actor;
                if (!erase)
                {
                    cell.Solid = false;
                    if (actor == 14)
                    {
                        cell.TargetX = (short)FireMap.X(index);
                        cell.TargetY = (short)FireMap.Y(index);
                        teleport = index;
                        painting = false;
                    }
                }
            }
            edit.Cells[index] = cell;
        }

        private void Snapshot()
        {
            Push(undo);
            redo.Clear();
            dirty = true;
        }

        private void Push(List<FireMap.Cell[]> history)
        {
            if (history.Count == 48) history.RemoveAt(0);
            history.Add((FireMap.Cell[])edit.Cells.Clone());
        }

        private void History(List<FireMap.Cell[]> from, List<FireMap.Cell[]> to)
        {
            if (from.Count == 0) return;
            Push(to);
            Array.Copy(from[from.Count-1], edit.Cells, edit.Cells.Length);
            from.RemoveAt(from.Count-1);
            teleport = -1;
            dirty = true;
        }

        private void DrawTile(Rect r, int tile, int angle)
        {
            tile = FireMap.ResolveTile(tile, edit.Theme);
            int atlasNumber = GameManager.DECORS_ATLAS[tile];
            UIAtlas atlas = atlasNumber < decor.Length ? decor[atlasNumber] : null;
            Matrix4x4 matrix = GUI.matrix;
            if (angle != 0) GUIUtility.RotateAroundPivot(angle * 90, r.center);
            if (!DrawSprite(r, atlas, "decor" + tile))
            {
                Fill(r, Rim);
                GUI.Label(r, (tile + 1).ToString(), toolbar);
            }
            GUI.matrix = matrix;
        }

        private void DrawActor(Rect r, byte actor)
        {
            string sprite;
            switch (actor)
            {
                case 7: sprite = "Flamme01"; break;
                case 11: sprite = "Pnj1"; break;
                case 12: sprite = "Exit" + edit.Theme; break;
                case 13: DrawTile(r, 64, 0); return;
                default: sprite = null; break;
            }
            UIAtlas atlas;
            if (sprite != null && atlasBySprite.TryGetValue(sprite, out atlas) && DrawSprite(r, atlas, sprite)) return;
            string symbol = actor == 6 ? "▶" : actor == 12 ? "⇥" : actor == 11 ? "+" : actor == 7 ? "▲" :
                actor == 14 ? "↪" : actor == 3 ? "●" : actor == 2 ? "H" : actor == 21 ? "W" : "!";
            Fill(new Rect(r.x+2, r.y+2, r.width-4, r.height-4), Ink);
            GUI.Label(r, symbol, toolbar);
        }

        private static bool DrawSprite(Rect target, UIAtlas atlas, string spriteName)
        {
            if (atlas == null || atlas.texture == null) return false;
            UIAtlas.Sprite sprite = atlas.GetSprite(spriteName);
            if (sprite == null) return false;
            Rect uv = atlas.coordinates == UIAtlas.Coordinates.Pixels ?
                NGUIMath.ConvertToTexCoords(sprite.outer, atlas.texture.width, atlas.texture.height) : sprite.outer;
            GUI.DrawTextureWithTexCoords(target, atlas.texture, uv, true);
            return true;
        }

        private static string ActorName(byte actor)
        {
            switch (actor)
            {
                case 2: return T("Hydrant", "Гидрант");
                case 3: return T("Coin", "Монета");
                case 4: return T("Bomber", "Бомбардир");
                case 5: return T("Crawler", "Ползун");
                case 6: return T("Start", "Старт");
                case 7: return T("Fire", "Огонь");
                case 8: return T("Runner", "Бегун");
                case 9: return T("Spider", "Паук");
                case 10: return T("Thrower", "Метатель");
                case 11: return T("Survivor", "Пострадавший");
                case 12: return T("Exit", "Выход");
                case 13: return T("Spikes", "Шипы");
                case 14: return T("Teleport", "Телепорт");
                default: return T("Water tank", "Запас воды");
            }
        }
    }
}
