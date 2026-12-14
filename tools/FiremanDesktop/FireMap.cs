using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace FiremanDesktop
{
    internal sealed class InvalidDataException : IOException { }

    internal sealed class FireMap
    {
        internal const string Extension = ".firemap";
        internal const int MaxFile = 96 * 1024;
        internal const int MaxCells = 4096;
        internal const byte Spawn = 6, Exit = 12, Victim = 11, Floor = 254, Empty = 255;
        private const uint Magic = 0x50414d46; // FMAP
        internal const int Width = 96, Height = 48;
        internal const int MinX = -8, MinY = -8;

        internal struct Cell
        {
            internal byte Tile, Actor;
            internal bool Solid;
            internal byte Rotation;
            internal short TargetX, TargetY;

            internal static readonly Cell Blank = new Cell { Tile = Empty, Actor = Empty };
        }

        internal string Id, Name;
        internal int Theme = 1;
        internal readonly Cell[] Cells = new Cell[Width * Height];

        internal FireMap()
        {
            for (int i = 0; i < Cells.Length; i++)
                Cells[i] = Cell.Blank;
        }

        internal static FireMap Create(string name)
        {
            FireMap map = new FireMap { Id = Guid.NewGuid().ToString("N"), Name = name };
            for (int x = 0; x < 18; x++)
                map.Cells[Index(x, 11)] = new Cell { Tile = 0, Actor = Empty, Solid = true };
            map.Cells[Index(2, 10)].Actor = Spawn;
            map.Cells[Index(16, 10)].Actor = Exit;
            return map;
        }

        internal static int Index(int x, int y)
        {
            x -= MinX;
            y -= MinY;
            return x >= 0 && x < Width && y >= 0 && y < Height ? x + y * Width : -1;
        }

        internal static int X(int index) { return index % Width + MinX; }
        internal static int Y(int index) { return index / Width + MinY; }

        internal static bool HasActor(byte actor)
        {
            switch (actor)
            {
                case 2: case 3: case 4: case 5: case Spawn: case 7: case 8: case 9: case 10:
                case Victim: case Exit: case 13: case 14: case 21: return true;
                default: return false;
            }
        }

        internal string Validate()
        {
            int starts = 0, exits = 0, victims = 0, count = 0;
            foreach (Cell cell in Cells)
            {
                if (cell.Tile != Empty || cell.Actor != Empty || cell.Solid) count++;
                if (cell.Actor == Spawn) starts++;
                if (cell.Actor == Exit) exits++;
                if (cell.Actor == Victim) victims++;
                if (cell.Actor != Empty && cell.Solid) return "solid";
            }
            if (starts != 1 || exits != 1) return "markers";
            if (victims > 3 || count > MaxCells) return "capacity";
            return null;
        }

        internal static string Folder
        {
            get { return Path.Combine(UnityEngine.Application.persistentDataPath, "Maps"); }
        }

        internal static string CleanName(string name)
        {
            return string.IsNullOrEmpty(name) ? "" : name.Trim();
        }

        internal static bool IsControl(char ch) { return ch < 32 || ch >= 127 && ch <= 159; }

        internal static byte[] ReadBytes(BinaryReader source, int count)
        {
            byte[] data = new byte[count];
            for (int i = 0; i < count; i++) data[i] = source.ReadByte();
            return data;
        }

        internal void Save()
        {
            string folder = Folder;
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, Id + Extension);
            string temp = path + ".tmp";
            try
            {
                File.WriteAllBytes(temp, Serialize());
                LanSocket.ReplaceFile(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        internal byte[] Serialize()
        {
            byte[] title = Encoding.UTF8.GetBytes(Name);
            using (MemoryStream output = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(output))
            {
                writer.Write(Magic);
                writer.Write((byte)1);
                writer.Write((byte)Theme);
                writer.Write((byte)title.Length);
                writer.Write(title);
                for (int i = 0; i < Cells.Length; i++)
                {
                    Cell cell = Cells[i];
                    if (cell.Tile == Empty && cell.Actor == Empty && !cell.Solid) continue;
                    writer.Write((ushort)i);
                    writer.Write(cell.Tile);
                    writer.Write(cell.Actor);
                    writer.Write((byte)(cell.Rotation | (cell.Solid ? 4 : 0)));
                    if (cell.Actor == 14)
                    {
                        writer.Write(cell.TargetX);
                        writer.Write(cell.TargetY);
                    }
                }
                return output.ToArray();
            }
        }

        internal static FireMap Read(byte[] bytes)
        {
            if (bytes == null || bytes.Length > MaxFile) throw new InvalidDataException();
            using (MemoryStream stream = new MemoryStream(bytes))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                if (reader.ReadUInt32() != Magic || reader.ReadByte() != 1) throw new InvalidDataException();
                FireMap map = new FireMap { Theme = reader.ReadByte() };
                int length = reader.ReadByte();
                byte[] title = ReadBytes(reader, length);
                map.Name = CleanName(new UTF8Encoding(false, true).GetString(title));
                if (map.Theme < 1 || map.Theme > 3 || title.Length != length ||
                    map.Name.Length == 0 || map.Name.Length > 48 || Array.Exists(map.Name.ToCharArray(), IsControl))
                    throw new InvalidDataException();
                int last = -1;
                while (stream.Position < stream.Length)
                {
                    int index = reader.ReadUInt16();
                    byte tile = reader.ReadByte(), actor = reader.ReadByte(), flags = reader.ReadByte();
                    if (index <= last || index >= map.Cells.Length || (tile > 108 && tile != Empty) ||
                        (actor != Empty && !HasActor(actor)) || flags > 7)
                        throw new InvalidDataException();
                    last = index;
                    Cell cell = new Cell { Tile = tile, Actor = actor, Solid = (flags & 4) != 0,
                        Rotation = (byte)(flags & 3) };
                    if (actor == 14)
                    {
                        cell.TargetX = reader.ReadInt16();
                        cell.TargetY = reader.ReadInt16();
                        if (Index(cell.TargetX, cell.TargetY) < 0) throw new InvalidDataException();
                    }
                    map.Cells[index] = cell;
                }
                return map;
            }
        }

        internal static List<FireMap> Library()
        {
            var maps = new List<FireMap>();
            Directory.CreateDirectory(Folder);
            foreach (string path in LanSocket.Files(Folder, Extension))
            {
                try
                {
                    FireMap map;
                    using (FileStream file = File.OpenRead(path))
                    using (BinaryReader reader = new BinaryReader(file))
                    {
                        if (file.Length > MaxFile) continue;
                        map = Read(ReadBytes(reader, (int)file.Length));
                    }
                    map.Id = Path.GetFileNameWithoutExtension(path);
                    maps.Add(map);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (ArgumentException) { }
            }
            maps.Sort(delegate(FireMap a, FireMap b) { return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase); });
            return maps;
        }

        internal static int ResolveTile(int tile, int theme)
        {
            // The game's atlas has a world-dependent slot at index 64.
            return tile == 64 ? (theme == 1 ? 60 : theme == 2 ? 61 : 80) : tile;
        }

        internal byte[] NativeLevel()
        {
            if (Validate() != null) throw new InvalidDataException();
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                int objects = 0;
                foreach (Cell cell in Cells)
                {
                    if (cell.Tile != Empty) objects++;
                    if (cell.Actor != Empty) objects++;
                }
                writer.Write(objects);
                for (int i = 0; i < Cells.Length; i++)
                {
                    Cell cell = Cells[i];
                    if (cell.Tile != Empty)
                    {
                        WriteRecord(writer, 0, i, cell.Rotation != 0 ? 1 : 0);
                        writer.Write((byte)(ResolveTile(cell.Tile, Theme) + 1));
                        if (cell.Rotation != 0) writer.Write((short)(cell.Rotation * 90));
                    }
                    if (cell.Actor == Empty) continue;
                    WriteRecord(writer, cell.Actor, i, 0);
                    if (cell.Actor == 5) writer.Write((short)3);
                    if (cell.Actor == 13) writer.Write((byte)(ResolveTile(64, Theme) + 1));
                    if (cell.Actor == 14)
                    {
                        writer.Write(cell.TargetX);
                        writer.Write(cell.TargetY);
                    }
                }

                long start = stream.Position;
                writer.Write(0);
                int boxes = 0;
                // Merge adjacent collision cells in each row to avoid seams and excess colliders.
                for (int y = MinY; y < MinY + Height; y++)
                {
                    int x = MinX;
                    while (x < MinX + Width)
                    {
                        if (!Cells[Index(x, y)].Solid) { x++; continue; }
                        int left = x++;
                        while (x < MinX + Width && Cells[Index(x, y)].Solid) x++;
                        writer.Write((short)left);
                        writer.Write((short)y);
                        writer.Write((short)x);
                        writer.Write((short)(y + 1));
                        boxes++;
                    }
                }
                stream.Position = start;
                writer.Write(boxes);
                return stream.ToArray();
            }
        }

        private static void WriteRecord(BinaryWriter writer, byte kind, int index, int flags)
        {
            writer.Write(kind);
            writer.Write((short)X(index));
            writer.Write((short)Y(index));
            writer.Write((byte)(0x70 | flags));
        }
    }
}
