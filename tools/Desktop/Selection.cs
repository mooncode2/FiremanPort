using static DesktopText;
using System;
using UnityEngine;
using Keys = UnityEngine.Input;
using Wall = FireMap.Wall;

public sealed partial class FiremanDesktop
{
    bool selecting, selected, duplicate;
    int anchorX, anchorY;
    Wall area;

    void ClearSelection() { selecting = selected = duplicate = false; }

    bool SelectionInput(int x, int y)
    {
        if (Ev.type == EventType.MouseDown && Ev.button == 0 && Ev.shift)
        {
            GUIUtility.keyboardControl = 0;
            selecting = selected = true;
            duplicate = drag = pan = aiming = false;
            anchorX = x; anchorY = y;
        }
        if (selecting && (Ev.type == EventType.MouseDrag || Ev.type == EventType.MouseDown))
        {
            area = new Wall(Math.Min(x, anchorX), Math.Min(y, anchorY), Math.Max(x, anchorX) + 1, Math.Max(y, anchorY) + 1);
            Ev.Use();
            return true;
        }
        if (selected && Ev.type == EventType.MouseDown && Ev.button != 2)
        {
            if (duplicate && Ev.button == 0) TransformArea(x - area.x, y - area.y, true, false);
            else ClearSelection();
            Ev.Use();
            return true;
        }
        return false;
    }

    void SelectionKeys()
    {
        if (!duplicate && !selecting && Keys.GetKeyDown(KeyCode.F))
        {
            if (layer == 3) { Notify(L("Выберите блок, декор или стену", "Select block, scenery or wall")); return; }
            try
            {
                var next = map.FillArea(area, layer, brush, erase);
                Remember();
                map = next;
                dirty = true;
                ClearSelection();
            }
            catch (FormatException e) { Notify(e.Message); }
            return;
        }
        if (Ctrl && Keys.GetKeyDown(KeyCode.D)) duplicate = true;
        bool eraseArea = Keys.GetKeyDown(KeyCode.Delete);
#if FIREMAN_MAC
        eraseArea |= Keys.GetKeyDown(KeyCode.Backspace);
#endif
        if (eraseArea) { TransformArea(0, 0, false, true); return; }
        int dx = Keys.GetKeyDown(KeyCode.LeftArrow) ? -1 : Keys.GetKeyDown(KeyCode.RightArrow) ? 1 : 0;
        int dy = Keys.GetKeyDown(KeyCode.UpArrow) ? -1 : Keys.GetKeyDown(KeyCode.DownArrow) ? 1 : 0;
        if (dx != 0 || dy != 0) TransformArea(dx, dy, false, false);
    }

    void TransformArea(int dx, int dy, bool copy, bool delete)
    {
        try
        {
            var next = map.Transform(area, dx, dy, copy, delete);
            Remember();
            map = next;
            dirty = true;
            duplicate = false;
            if (delete) ClearSelection();
            else area = new Wall(area.x + dx, area.y + dy, area.right + dx, area.bottom + dy);
        }
        catch (FormatException e) { Notify(e.Message); }
    }

    void DrawSelection(int x, int y)
    {
        if (!selected) return;
        int w = (area.right - area.x) * zoom, h = (area.bottom - area.y) * zoom;
        Fill(originX + area.x * zoom, originY + area.y * zoom, w, h, new Color(1, .78f, .15f, .36f));
        if (duplicate) Fill(originX + x * zoom, originY + y * zoom, w, h, new Color(.1f, .95f, .9f, .38f));
        Fill(0, 485, 972, 50, Navy);
        Label(0, 485, 972, 50, duplicate ? L("Укажите левый верхний угол копии    ·    Esc отменяет", "Pick the top left corner of the copy    ·    Esc cancels") :
            L("Стрелки — сдвиг    F — заливка    Ctrl+D — копия    Delete — удалить    Esc — снять", "Arrows — move    F — fill    Ctrl+D — copy     Delete — remove     Esc — clear"), 19, Gold);
    }
}
