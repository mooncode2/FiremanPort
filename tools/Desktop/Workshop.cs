using static DesktopText;
using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class FiremanDesktop
{
    sealed class Entry
    {
        public string path, title;
        public int theme;
        public byte[] data;
    }
    static string Folder => Path.Combine(Application.persistentDataPath, "MyLevels");
    readonly List<Entry> maps = new List<Entry>();
    int shelf;
    Entry current, remove;
    FireMap map;
    bool dirty, discard;

    // Directory.GetFiles is stripped from this Unity build. Read the actual
    // directory so moving a map to a different profile needs no preference keys.
    static List<string> Files()
    {
        var names = new List<string>();
        IntPtr dir = Native.opendir(Folder);
        if (dir == IntPtr.Zero) throw new IOException(L("Не удалось открыть папку карт", "Could not open the levels folder"));
        try
        {
            IntPtr entry;
            while ((entry = Native.readdir(dir)) != IntPtr.Zero)
            {
                var name = System.Runtime.InteropServices.Marshal.PtrToStringAnsi(new IntPtr(entry.ToInt64() + Native.NameOffset));
                if (name.EndsWith(".firemap")) names.Add(Path.Combine(Folder, name));
            }
        }
        finally { Native.closedir(dir); }
        return names;
    }

    void Library()
    {
        maps.Clear();
        remove = null;
        Show(Page.Library);
        try
        {
            Directory.CreateDirectory(Folder);
            foreach (string path in Files())
            {
                try
                {
                    using (var stream = File.OpenRead(path))
                    using (var r = new BinaryReader(stream))
                    {
                        if (stream.Length > FireMap.MaxBytes + 200 || r.ReadInt32() != 0x314D5246) throw new FormatException();
                        var e = new Entry { path = path, theme = r.ReadByte(), title = r.ReadString() };
                        byte[] data = new byte[stream.Length - stream.Position];
                        for (int i = 0; i < data.Length; i++) data[i] = r.ReadByte();
                        e.data = data;
                        if (e.theme < 1 || e.theme > 3 || e.title.Length > 32) throw new FormatException();
                        FireMap.Parse(e.data);
                        maps.Add(e);
                    }
                }
                catch (Exception) { Notify(L("Пропущена повреждённая карта ", "Skipped a damaged map ") + Path.GetFileName(path)); }
            }
            maps.Sort((a, b) => string.Compare(a.title, b.title));
            shelf = Mathf.Clamp(shelf, 0, Mathf.Max(0, (maps.Count - 1) / 5));
        }
        catch (Exception e) { Notify(e.Message); }
    }

    void LibraryUI()
    {
        Panel(103, 34, 1074, 652, coop ? L("Мои уровни вдвоём", "My co-op levels") : L("Мои уровни", "My levels"));
        if (remove != null)
        {
            Label(160, 232, 960, 70, L("Удалить «", "Delete «") + remove.title + "»?", 29);
            if (Button(314, 368, 302, 65, L("Отмена", "Cancel"), true)) remove = null;
            if (Button(665, 368, 302, 65, L("Удалить", "Delete")))
            {
                try { File.Delete(remove.path); Library(); }
                catch (Exception e) { Notify(e.Message); }
            }
            return;
        }
        if (Button(149, 137, 309, 58, L("+ Новый", "+ New"), true)) Edit(FireMap.Example(), L("Первый вызов", "First call"));
        if (Button(486, 137, 280, 58, L("Пустой", "Blank"))) Edit(new FireMap(), L("Новый уровень", "New level"));
        if (Button(793, 137, 336, 58, L("Копия из кампании", "Copy from campaign"))) { copying = true; Show(Page.Levels); }
        if (maps.Count == 0)
        {
            Icon("Shop_03_DocHead", 570, 259, 140, 150);
            Label(150, 432, 980, 50, L("Создайте уровень или возьмите за основу карту кампании", "Create a level or copy one from the campaign"), 24, Ice);
        }
        for (int i = 0; i < 5 && shelf * 5 + i < maps.Count; i++)
        {
            var e = maps[shelf * 5 + i];
            int y = 212 + i * 77;
            Fill(148, y, 982, 69, Steel);
            Icon("PostalCard_" + cards[e.theme - 1], 155, y + 4, 100, 61);
            Label(261, y, 405, 69, e.title, 21);
            if (Button(679, y + 8, 174, 53, L("Изменить", "Edit"), false, 20)) Edit(FireMap.Parse(e.data), e.title, e);
            if (Button(866, y + 8, 176, 53, L("Играть", "Play"), true, 21))
            {
                world = e.theme;
                PlayMap(FireMap.Parse(e.data), Page.Library);
            }
            if (Button(1053, y + 8, 66, 53, "×", false, 30)) remove = e;
        }
        if (shelf > 0 && Button(400, 607, 96, 51, "<")) shelf--;
        if ((shelf + 1) * 5 < maps.Count && Button(784, 607, 96, 51, ">")) shelf++;
        if (maps.Count > 0) Label(516, 607, 248, 51, (shelf + 1) + " / " + ((maps.Count + 4) / 5), 22, Ice);
    }

    void CopyMap(int n)
    {
        try { Edit(FireMap.Parse(Campaign(world, n), VarsManager.GameMode, true), L("Копия ", "Copy ") + world + "-" + n); }
        catch (Exception e) { Notify(e.Message); }
    }
    static byte[] Campaign(int w, int n)
    {
        var asset = Resources.Load("Levels/level_" + w + "_" + n.ToString("00"), typeof(TextAsset)) as TextAsset;
        if (asset == null) throw new FormatException(L("Карта не найдена", "Map not found"));
        return asset.bytes;
    }
    void Edit(FireMap data, string title, Entry source = null)
    {
        current = new Entry { path = source == null ? null : source.path, title = title };
        if (source != null) world = source.theme;
        map = data;
        dirty = source == null; erase = aiming = drag = pan = false;
        ClearSelection();
        discard = false;
        undo.Clear(); redo.Clear();
        brush = new FireMap.Piece(0, 0, 0) { tile = 7 };
        layer = 0; sheet = 0; zoom = 40; grid = true;
        CenterMap();
        Show(Page.Editor);
    }
    void SaveMap()
    {
        try
        {
            var bytes = map.Bytes();
            FireMap.Parse(bytes);
            if (current.title.Trim().Length == 0) throw new FormatException(L("Введите название", "Enter a name"));
            if (current.path == null) current.path = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".firemap");
            string temp = current.path + ".tmp";
            using (var w = new BinaryWriter(File.Create(temp)))
            {
                w.Write(0x314D5246); w.Write((byte)world); w.Write(current.title); w.Write(bytes);
            }
            if (Native.rename(temp, current.path) != 0) throw new IOException(L("Не удалось сохранить карту", "Could not save the level"));

            dirty = false;
            Notify(L("Сохранено   ", "Saved   ") + current.title);
        }
        catch (Exception ex) { Notify(ex.Message); }
    }
    void PlayMap(FireMap data, Page origin)
    {
        try
        {
            byte[] bytes = data.Bytes();
            FireMap.Parse(bytes).Validate();
            Launch(world, 0, bytes, origin);
        }
        catch (Exception ex) { Notify(ex.Message); }
    }
    void ExitEditor()
    {
        if (selected || aiming) { ClearSelection(); aiming = false; return; }
        if (discard) { discard = false; return; }
        if (dirty) { discard = true; return; }
        Library();
    }
}
