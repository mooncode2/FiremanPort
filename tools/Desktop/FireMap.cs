using static DesktopText;
using System;
using System.IO;
using System.Collections.Generic;

// Matches LevelLoader and ByteArrayReader. Coordinates are signed, wall ends are exclusive.
internal sealed class FireMap
{
    internal sealed class Piece
    {
        public int type, x, y, tile = 1, a, b, angle, flip, ox, oy, tag, state, ttl;
        public Piece(int kind, int col, int row) { type = kind; x = col; y = row; }
        public Piece Copy() => (Piece)MemberwiseClone();
        bool Transformable => type == 0 || type == 1 || type == 13 || type == 20;
        bool Tagged => type == 1 || type == 18 || type == 19 || type == 20;

        public void Write(BinaryWriter w)
        {
            int flags = 112 | (angle != 0 ? 1 : 0) | (flip != 0 ? 2 : 0) | (ox != 0 ? 4 : 0) | (oy != 0 ? 8 : 0) | (tag != 0 ? 128 : 0);
            w.Write((byte)type); w.Write((short)x); w.Write((short)y); w.Write((byte)flags);
            if (type == 1 || type == 14 || type == 15) { w.Write((short)a); w.Write((short)b); }
            if (type == 5 || type == 17) w.Write((short)a);
            if (type == 0 || type == 1 || type == 13) w.Write((byte)tile);
            if (Transformable)
            {
                if (angle != 0) w.Write((short)angle);
                if (flip != 0) w.Write((byte)flip);
                if (ox != 0) w.Write((short)ox);
                if (oy != 0) w.Write((short)oy);
            }
            if (Tagged && tag != 0) w.Write((short)tag);
            if (type == 1 || type == 20) w.Write((byte)state);
            if (type == 20 && (state & 2) != 0) w.Write(ttl);
        }

        public static Piece Read(BinaryReader r, int mode)
        {
            var p = new Piece(r.ReadByte(), r.ReadInt16(), r.ReadInt16());
            int t = p.type, f = r.ReadByte();
            Check(t <= 21 && t != 18 && Math.Abs(p.x) <= 512 && Math.Abs(p.y) <= 512);
            if (t == 1 || t == 14 || t == 15) { p.a = r.ReadInt16(); p.b = r.ReadInt16(); }
            if (t == 5 || t == 17) p.a = r.ReadInt16();
            if (t == 0 || t == 1 || t == 13) p.tile = r.ReadByte();
            if (p.Transformable)
            {
                if ((f & 1) != 0) p.angle = r.ReadInt16();
                if ((f & 2) != 0) p.flip = r.ReadByte();
                if ((f & 4) != 0) p.ox = r.ReadInt16();
                if ((f & 8) != 0) p.oy = r.ReadInt16();
            }
            if (p.Tagged && (f & 128) != 0) p.tag = r.ReadInt16();
            if (t == 1 || t == 20) p.state = r.ReadByte();
            if (t == 20 && (p.state & 2) != 0) p.ttl = r.ReadInt32();
            Check(p.flip <= 4 && p.tile <= 109 && (p.tile > 0 || t == 13 || t == 1));
            if (t == 15) Check(p.a >= 0 && p.a <= 23);
            if (t == 17) Check(p.a >= 0 && p.a <= 4);
            Check(Math.Abs(p.a) <= 512 && Math.Abs(p.b) <= 512);
            return (f & (mode << 4)) != 0 ? p : null;
        }
    }

    internal struct Wall
    {
        public int x, y, right, bottom;
        public Wall(int a, int b, int c, int d) { x = a; y = b; right = c; bottom = d; }
        public bool Has(int col, int row) => x <= col && col < right && y <= row && row < bottom;
    }

    public readonly List<Piece> pieces = new List<Piece>();
    public readonly List<Wall> walls = new List<Wall>();
    public const int MaxBytes = 160000, MaxCount = 4000;
    public Piece Find(int t) => pieces.Find(p => p.type == t);
    public int Count(int t) => pieces.FindAll(p => p.type == t).Count;
    public bool Solid(int x, int y) { foreach (var w in walls) if (w.Has(x, y)) return true; return false; }

    public void WallAt(int x, int y, bool solid)
    {
        if (solid)
        {
            if (!Solid(x, y)) walls.Add(new Wall(x, y, x + 1, y + 1));
            return;
        }
        for (int i = walls.Count - 1; i >= 0; i--)
        {
            var w = walls[i];
            if (!w.Has(x, y)) continue;
            walls.RemoveAt(i);
            if (y > w.y) walls.Add(new Wall(w.x, w.y, w.right, y));
            if (y + 1 < w.bottom) walls.Add(new Wall(w.x, y + 1, w.right, w.bottom));
            if (x > w.x) walls.Add(new Wall(w.x, y, x, y + 1));
            if (x + 1 < w.right) walls.Add(new Wall(x + 1, y, w.right, y + 1));
        }
    }

    // Replace only the active terrain layers. Keep actors and portal targets intact.
    public FireMap FillArea(Wall area, int layer, Piece brush, bool erase)
    {
        Check(layer >= 0 && layer <= 2 && brush.type == 0);
        Check(area.x >= -512 && area.y >= -512 && area.right <= 513 && area.bottom <= 513 &&
              area.x < area.right && area.y < area.bottom);
        var next = new FireMap();
        foreach (var p in pieces)
            if (layer == 2 || p.type != 0 || !area.Has(p.x, p.y)) next.pieces.Add(p.Copy());
        if (layer != 2 && !erase)
        {
            if (next.pieces.Count + (area.right - area.x) * (area.bottom - area.y) > MaxCount)
                throw new FormatException(L("Слишком большая область", "Selection too large"));
            for (int y = area.y; y < area.bottom; y++)
                for (int x = area.x; x < area.right; x++)
                {
                    var tile = brush.Copy();
                    tile.x = x; tile.y = y;
                    next.pieces.Add(tile);
                }
        }
        if (layer == 1) next.walls.AddRange(walls);
        else
        {
            CutWalls(area, next.walls, null, 0, 0, false);
            if (!erase) next.walls.Add(area);
        }
        Check(next.walls.Count <= MaxCount);
        return next;
    }

    // Clone before applying a multi-layer edit so a rejected move is atomic.
    public FireMap Transform(Wall area, int dx, int dy, bool copy, bool delete)
    {
        var target = new Wall(area.x + dx, area.y + dy, area.right + dx, area.bottom + dy);
        Check(target.x >= -512 && target.y >= -512 && target.right <= 513 && target.bottom <= 513);
        var next = new FireMap();
        var moved = new List<Piece>();
        foreach (var source in pieces)
        {
            if (area.Has(source.x, source.y))
            {
                if (copy && (source.type == 6 || source.type == 12))
                    throw new FormatException(L("Исключите из копии старт и выход", "Exclude the start and exit from the copy"));
                if (!delete)
                {
                    var p = source.Copy();
                    p.x += dx; p.y += dy;
                    moved.Add(p);
                }
                if (!copy) continue;
            }
            next.pieces.Add(source.Copy());
        }
        if (!delete && next.pieces.Find(p => target.Has(p.x, p.y)) != null)
            throw new FormatException(L("Место занято", "Tile occupied"));
        if (!copy && !delete)
            foreach (var p in next.pieces) MovePortal(p, area, dx, dy);
        foreach (var p in moved) { MovePortal(p, area, dx, dy); next.pieces.Add(p); }

        var shifted = new List<Wall>();
        CutWalls(area, next.walls, delete ? null : shifted, dx, dy, copy);
        if (!delete)
            foreach (var w in next.walls)
                if (w.x < target.right && target.x < w.right && w.y < target.bottom && target.y < w.bottom)
                    throw new FormatException(L("Место занято стеной", "A wall is in the way"));
        next.walls.AddRange(shifted);
        Check(next.walls.Count <= MaxCount && next.pieces.Count <= MaxCount);
        return next;
    }

    void CutWalls(Wall area, List<Wall> remaining, List<Wall> shifted, int dx, int dy, bool copy)
    {
        foreach (var w in walls)
        {
            int x = Math.Max(w.x, area.x), y = Math.Max(w.y, area.y);
            int right = Math.Min(w.right, area.right), bottom = Math.Min(w.bottom, area.bottom);
            if (x >= right || y >= bottom) { remaining.Add(w); continue; }
            if (shifted != null) shifted.Add(new Wall(x + dx, y + dy, right + dx, bottom + dy));
            if (copy) { remaining.Add(w); continue; }
            if (w.y < y) remaining.Add(new Wall(w.x, w.y, w.right, y));
            if (bottom < w.bottom) remaining.Add(new Wall(w.x, bottom, w.right, w.bottom));
            if (w.x < x) remaining.Add(new Wall(w.x, y, x, bottom));
            if (right < w.right) remaining.Add(new Wall(right, y, w.right, bottom));
        }
    }

    static void MovePortal(Piece p, Wall area, int dx, int dy)
    {
        if (p.type == 14 && area.Has(p.a, p.b)) { p.a += dx; p.b += dy; }
    }

    public void Validate()
    {
        if (Count(6) != 1 || Count(12) != 1) throw new FormatException(L("Нужны один старт и один выход", "Place one start and one exit"));
        if (Count(11) > 3) throw new FormatException(L("Можно поставить до трёх жителей", "Up to three survivors are allowed"));
        if (Count(3) > 45 || Count(21) > 45) throw new FormatException(L("Не больше 45 монет и 45 баков", "Up to 45 coins and 45 tanks are allowed"));
        if (pieces.Find(p => (p.type == 6 || p.type == 12) && Solid(p.x, p.y)) != null)
            throw new FormatException(L("Освободите старт и выход от стен", "Remove walls from the start and exit"));
        Check(pieces.FindAll(p => p.type != 0).Count <= 600);
    }

    static void Check(bool ok) { if (!ok) throw new FormatException(L("Недопустимые данные уровня", "Invalid level data")); }

    public static FireMap Parse(byte[] bytes, int mode = 1, bool campaign = false)
    {
        Check(bytes.Length <= MaxBytes);
        var map = new FireMap();
        using (var stream = new MemoryStream(bytes))
        using (var r = new BinaryReader(stream))
        {
            int count = r.ReadInt32();
            Check(count >= 0 && count <= MaxCount);
            for (int i = 0; i < count; i++)
            {
                var p = Piece.Read(r, mode);
                if (p != null) map.pieces.Add(p);
            }
            int walls = r.ReadInt32();
            Check(walls >= 0 && walls <= MaxCount);
            for (int i = 0; i < walls; i++)
            {
                var w = new Wall(r.ReadInt16(), r.ReadInt16(), r.ReadInt16(), r.ReadInt16());
                Check(w.right > w.x && w.bottom > w.y && w.x >= -512 && w.y >= -512 && w.right <= 513 && w.bottom <= 513);
                map.walls.Add(w);
            }
            // Original files have a reserved trailer which the player ignores.
            Check(campaign || stream.Position == bytes.Length);
        }
        return map;
    }

    public byte[] Bytes()
    {
        Check(pieces.Count <= MaxCount && walls.Count <= MaxCount);
        using (var stream = new MemoryStream())
        using (var w = new BinaryWriter(stream))
        {
            w.Write(pieces.Count);
            foreach (var p in pieces) p.Write(w);
            w.Write(walls.Count);
            foreach (var b in walls)
            {
                w.Write((short)b.x); w.Write((short)b.y); w.Write((short)b.right); w.Write((short)b.bottom);
            }
            return stream.ToArray();
        }
    }

    public static FireMap Example()
    {
        var m = new FireMap();
        for (int x = 0; x < 23; x++) m.pieces.Add(new Piece(0, x, 9) { tile = 7 });
        m.walls.Add(new Wall(0, 9, 23, 10));
        m.pieces.Add(new Piece(6, 2, 8));
        m.pieces.Add(new Piece(2, 5, 8));
        m.pieces.Add(new Piece(7, 10, 8));
        m.pieces.Add(new Piece(3, 12, 8));
        m.pieces.Add(new Piece(11, 15, 8));
        m.pieces.Add(new Piece(12, 20, 8));
        return m;
    }
}
