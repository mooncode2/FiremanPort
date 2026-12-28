static void Check(bool ok) { if (!ok) throw new Exception("Map check failed"); }
var files = Directory.GetFiles("source/UnityProject/Assets/Resources/levels", "level_*.bytes");
Check(files.Length == 72);
foreach (var path in files)
    foreach (int mode in new[] { 1, 2, 4 })
    {
        try
        {
            var map = FireMap.Parse(File.ReadAllBytes(path), mode, true);
            map.Validate();
            var bytes = map.Bytes();
            var copy = FireMap.Parse(bytes);
            copy.Validate();
            Check(bytes.SequenceEqual(copy.Bytes()));
        }
        catch (Exception e) { throw new Exception(path + " mode " + mode, e); }
    }
var example = FireMap.Example();
example.Validate();
example.WallAt(9, 9, false);
Check(!example.Solid(9, 9) && example.Solid(8, 9) && example.Solid(10, 9));
example.WallAt(9, 9, true);
Check(FireMap.Parse(example.Bytes()).Solid(9, 9));
var area = new FireMap.Wall(10, 8, 13, 10);
var tile = new FireMap.Piece(0, 0, 0) { tile = 8, angle = 90 };
var filled = FireMap.Parse(example.FillArea(area, 0, tile, false).Bytes());
Check(filled.Solid(10, 8) && filled.Count(3) == 1 && filled.Count(7) == 1);
Check(filled.pieces.Count(p => p.type == 0 && p.tile == 8 && p.angle == 90) == 6);
var hollow = filled.FillArea(area, 2, tile, true);
Check(!hollow.Solid(10, 9) && hollow.Solid(13, 9) && hollow.Count(0) == filled.Count(0));
var hidden = filled.FillArea(area, 1, tile, true);
Check(hidden.Solid(10, 8) && hidden.Count(0) == filled.Count(0) - 6 && hidden.Count(3) == 1);
try { example.FillArea(new FireMap.Wall(-512, -512, 513, 513), 0, tile, false); throw new Exception("Oversized fill"); }
catch (FormatException) { }
Check(!example.Solid(10, 8) && example.Count(0) == 23);
Console.WriteLine("Terrain fill, layer erase, actor preservation and atomic limits passed");
var shifted = example.Transform(area, 0, -4, false, false);
Check(!shifted.Solid(10, 9) && shifted.Solid(10, 5) && shifted.Find(3).y == 4);
Check(shifted.Transform(area, 0, 0, false, true).Solid(9, 9));
var clone = example.Transform(area, 0, -4, true, false);
Check(clone.Count(3) == 2 && clone.Solid(10, 9) && clone.Solid(10, 5));
Check(clone.Transform(area, 0, 0, false, true).Count(3) == 1);
try { example.Transform(area, 1, 0, true, false); throw new Exception("Collision accepted"); }
catch (FormatException) { }
var portal = new FireMap.Piece(14, 6, 8) { a = 11, b = 9 };
example.pieces.Add(portal);
Check(example.Transform(area, 0, -4, false, false).Find(14).b == 5);
Check(portal.b == 9);
try { example.Transform(new FireMap.Wall(2, 8, 3, 9), 0, -3, true, false); throw new Exception("Start copied"); }
catch (FormatException) { }
var invalid = FireMap.Example();
invalid.WallAt(2, 8, true);
try { invalid.Validate(); throw new Exception("Blocked start accepted"); }
catch (FormatException) { }
foreach (var bad in new[] { new byte[0], BitConverter.GetBytes(-1), example.Bytes()[..^1] })
{
    try { FireMap.Parse(bad); throw new Exception("Invalid map accepted"); }
    catch (Exception e) when (e is FormatException or EndOfStreamException) { }
}
Console.WriteLine("72 levels × 3 modes, walls and malformed input passed");
if (args.Contains("--lan")) LanTest.Run();

// Delayed host acknowledgements should preserve the latest local movement,
// including reversals and jumps. Repeat with more than a full history window.
var prediction = new MovementPrediction();
for (int i = 0; i < 600; i++)
{
    int n = prediction.Record(i * 7, i % 3 * 20);
    if (n > 8) Check(prediction.Confirm(n - 8, (i - 8) * 7, (i - 8) % 3 * 20));
    prediction.Step(.02f, out float dx, out float dy);
    Check(dx == 0 && dy == 0);
}
int a = prediction.Record(10, 20), b = prediction.Record(20, 30);
Check(prediction.Confirm(a, 22, 8));
prediction.Step(.02f, out float firstX, out float firstY);
Check(firstX > 0 && firstX <= 2.4f && firstY == -firstX);
Check(prediction.Confirm(b, 32, 18));
Check(prediction.Confirm(a, -500, 0)); // stale packet
prediction.Step(.02f, out float nextX, out float nextY);
Check(nextX > 0 && nextX < firstX && nextY == -nextX);
Check(!prediction.Confirm(prediction.Record(30, 10), 250, 10));
prediction.Rebase();
prediction.Step(.02f, out float resetX, out float resetY);
Check(resetX == 0 && resetY == 0);
int expired = prediction.Record(0, 0);
for (int i = 0; i < 256; i++) prediction.Record(i, 0);
Check(!prediction.Confirm(expired, 0, 0));
Console.WriteLine("Delayed input, correction bounds, duplicate acknowledgements and recovery passed");

var pack = new MovementPrediction();
int shot = pack.Record(0, 0, .9f), jet = pack.Record(0, 0, .7f);
Check(pack.Confirm(shot, 0, 0));
Check(Math.Abs(pack.ReconcileWater(shot, .8f, .6f) - .5f) < .0001);
Check(pack.Confirm(jet, 0, 0));
Check(pack.ReconcileWater(jet, .6f, .5f) == .5f);
Check(pack.ReconcileWater(jet, .6f, .4f) == .4f);

var ledger = new PickupLedger();
Check(ledger.Request(1, 1) == 1 && ledger.Request(1, 1) == 0);
ledger.Snapshot(0, 0, new() { 1 }, false);
Check(ledger.Pending == 1 && ledger.Has(1));
// The partner touched the same coin before the preview was acknowledged.
ledger.Snapshot(1, 0, new(), false);
Check(ledger.Pending == 0 && ledger.Total == 1 && !ledger.Has(1));
ledger.Snapshot(1, 1, new(), false);
Check(ledger.Request(2, 2) == 2 && ledger.Pending == 2);
ledger.Snapshot(1, 2, new() { 2 }, false);
Check(ledger.Pending == 0 && ledger.Request(2, 2) == 3);
ledger.Snapshot(3, 3, new(), false);
Check(ledger.Request(3, 1) == 4);
ledger.Snapshot(3, 3, new() { 3 }, true);
Check(ledger.Pending == 0 && ledger.Total == 3);
Check(!ledger.Settle(false) && ledger.Settle(true) && !ledger.Settle(true));
Check(ledger.Request(4, 1) == 0 && new PickupLedger().Request(1, 2) == 1);
Console.WriteLine("Predicted water, contested pickups, retries and single settlement passed");

// A lost key-down is recovered by the next frame, even if released already.
var source = new MotionInput();
var remote = new MotionInput();
var frame = new byte[5];
source.Encode(frame, 0, 48, -1, .5f);
var delayed = (byte[])frame.Clone();
source.Encode(frame, 0, 0, -1, .5f);
Check(remote.Accept(2, frame, 0) && remote.Held == 0 && remote.Edges == 48);
Check(remote.X == -1 && Math.Abs(remote.Y - .5f) < .003f);
remote.BeginFrame();
Check(!remote.Accept(1, delayed, 0) && !remote.Accept(2, frame, 0));
Check(remote.Accept(3, frame, 0) && remote.Edges == 0);
// Alternating UDP and TCP deliveries use the same counters across byte wrap.
for (int i = 0; i < 300; i++)
{
    remote.BeginFrame();
    source.Encode(frame, 0, 32, 1, .25f);
    Check(remote.Accept(4 + i * 2, frame, 0) && remote.Edges == 32);
    source.Encode(frame, 0, 0, 1, .25f);
    Check(remote.Accept(5 + i * 2, frame, 0) && remote.Held == 0 && remote.Edges == 32);
}
Check(!remote.Accept(999, new byte[4], 0));
Console.WriteLine("Lost taps, aim, frame reordering, duplicates and counter wrap passed");

// Verify the same validation failure in both locales without changing the map.
foreach (bool english in new[] { false, true, false })
{
    DesktopText.English = english;
    try { new FireMap().Validate(); throw new Exception("Empty map accepted"); }
    catch (FormatException e)
    {
        Check(e.Message == (english ? "Place one start and one exit" : "Нужны один старт и один выход"));
    }
}
Console.WriteLine("Russian and English editor validation passed");
