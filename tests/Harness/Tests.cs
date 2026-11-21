using System;
using System.IO;
using System.Linq;
using System.Text;
using ReConfig.Config;
using ReConfig.UI;

public static class Tests
{
    static int _fail;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "PASS " : "FAIL ") + what); if (!ok) _fail++; }

    public static int Run(string fixtures)
    {
        var src = fixtures;
        var work = Path.Combine(Path.GetTempPath(), "ReConfig-tests");
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        foreach (var f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(work, Path.GetFileName(f)));
        SafeFile.BackupDirectory = Path.Combine(work, "backups");

        // 1. Round trip: every file parses and writes back byte-identical.
        foreach (var f in Directory.GetFiles(work, "*.cfg"))
        {
            var bytes = File.ReadAllBytes(f);
            var doc = CfgDocument.Parse(bytes);
            Check(doc.GetBytes().SequenceEqual(bytes), "round trip " + Path.GetFileName(f) + " (" + doc.Entries.Count + " entries, " + doc.MalformedLines + " malformed)");
        }

        // 2. CRLF + BOM + odd spacing preserved; only the edited line changes.
        var crlf = "\uFEFF## Settings file was created by plugin Test v1.2.3\r\n## Plugin GUID: com.test\r\n\r\n[A]\r\n\r\n## Desc\r\n# Setting type: Single\r\n# Default value: 0.5\r\n# Acceptable value range: From -1.5 to 2.25\r\nX    =   0.5   \r\nY=hello\r\n\r\n[B]\r\nZ = true\r\nthis line is junk\r\n";
        var p = Path.Combine(work, "crlf.cfg");
        File.WriteAllBytes(p, new UTF8Encoding(false).GetBytes(crlf));
        var fs = new FileConfigSource(p);
        Check(fs.DisplayName == "Test" && fs.Version == "1.2.3" && fs.Guid == "com.test", "header read");
        var x = fs.AllSettings().First(s => s.Key == "X");
        Check(x.Control == ControlKind.Slider && x.Min == -1.5 && x.Max == 2.25, "negative/decimal range parsed (" + x.Min + ".." + x.Max + ")");
        Check(fs.Warnings.Count == 1, "malformed line reported: " + string.Join("; ", fs.Warnings));
        Check(fs.TrySetValue(x, "1.25", false), "set X");
        var after = File.ReadAllText(p);
        Check(after == crlf.TrimStart((char)0xFEFF).Replace("X    =   0.5   \r\n", "X    =   1.25\r\n"), "only X's line changed, CRLF/BOM/junk kept");
        Check(File.ReadAllBytes(p)[0] == 0xEF, "BOM kept");
        Check(!fs.TrySetValue(x, "abc", false) && x.LastError != null, "invalid number rejected: " + x.LastError);
        Check(fs.TrySetValue(x, "99", false) && x.Value == "2.25", "clamped to range: " + x.Value);

        // 3. External change between read and write is not overwritten.
        File.WriteAllText(p, File.ReadAllText(p).Replace("Y=hello", "Y=changed outside"));
        File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddSeconds(5));
        var z = fs.AllSettings().First(s => s.Key == "Z");
        Check(fs.TrySetValue(z, "false", false), "set Z after outside edit");
        var t3 = File.ReadAllText(p);
        Check(t3.Contains("Y=changed outside") && t3.Contains("Z = false"), "outside edit kept and Z written");

        // 4. A file with every kind of setting.
        var evPath = Path.Combine(work, "com.example.everything.cfg");
        var ev = new FileConfigSource(evPath);
        Check(ev.DisplayName == "Everything Example" && ev.Version == "1.2.3", "header of example file");
        var get = new Func<string, Setting>(k => ev.AllSettings().First(s => s.Key == k));
        var before = File.ReadAllLines(evPath);
        var reaction = get("Reaction");
        Check(reaction.Control == ControlKind.Slider && reaction.Decimals == 3, "ranged Single is a slider, ReShade step rule: 3 decimals (step " + reaction.Step + ")");
        Check(ev.TrySetValue(reaction, "0.5", false), "set Reaction");
        var afterLines = File.ReadAllLines(evPath);
        var diffs = before.Zip(afterLines, (a, b) => a == b ? 0 : 1).Sum();
        Check(diffs == 1 && before.Length == afterLines.Length, "one line differs in the example file");
        Check(Directory.GetFiles(SafeFile.BackupDirectory).Any(f => f.Contains("com.example.everything.cfg")), "backup made");
        Check(get("TurnSpeed").Control == ControlKind.Slider && get("TurnSpeed").IsInteger, "ranged Int32 is an integer slider");
        Check(get("OffsetX").Min == -1000 && get("OffsetX").Max == 1000, "negative range end parsed");

        var mode = get("Mode");
        Check(mode.Control == ControlKind.Combo && mode.Options.Length == 4, "enum is a combo");
        Check(!ev.TrySetValue(mode, "Nobody", false), "invalid combo value rejected");
        Check(ev.TrySetValue(mode, "everyone", false) && mode.Value == "Everyone", "combo value canonical: " + mode.Value);
        Check(get("Quality").Control == ControlKind.Combo, "AcceptableValueList of strings is a combo");
        var ch = get("Channels");
        Check(ch.Control == ControlKind.Flags, "flags enum detected");
        Check(ev.TrySetValue(ch, "Error, Info", false) && ch.Value == "Info, Error", "flags in option order: " + ch.Value);
        Check(get("Enabled").Control == ControlKind.Checkbox, "Boolean is a checkbox");
        Check(get("ToggleKey").Control == ControlKind.Key, "KeyboardShortcut is a key box");
        Check(get("InputPath").Control == ControlKind.Text, "string named like a key stays text (metadata decides, not the name)");
        var tick = get("TickRate");
        Check(tick.Control == ControlKind.Number && tick.IsInteger, "unranged Int32 is a number box");
        Check(tick.Hint == ApplyHint.AfterRestart, "not-loaded file: applies after restart");
        Check(get("Scale").Control == ControlKind.Number && !get("Scale").IsInteger, "unranged Double is a number box");
        Check(get("TextColor").Control == ControlKind.Color, "Color setting");
        Check(get("Up").Control == ControlKind.Vector, "Vector3 setting");
        Check(get("Greeting").Value == "Hello \"golfers\"", "escaped string read: " + get("Greeting").Value);
        var orphan = get("OldSetting");
        Check(orphan.Orphan && orphan.Control == ControlKind.Text, "entry without metadata is text");

        var core = new FileConfigSource(Path.Combine(work, "BepInEx.cfg"));
        var lc = core.AllSettings().First(s => s.Key == "LogChannels");
        Check(lc.Control == ControlKind.Flags, "flags enum detected (BepInEx LogChannels)");

        // 5. Discovery: every .cfg is listed, other formats are listed but not edited.
        var cat = new ConfigCatalog(work, null);
        cat.Rescan();
        Check(cat.Sources.Any(x => x.DisplayName == "Disabled Example"), "catalog lists files of mods that aren't loaded");
        Check(cat.OtherFiles.Any(f => f.Path.EndsWith("Example.presets.json")), "non-.cfg files listed separately");

        // Strings with escapes round-trip through BepInEx's escaping.
        var sp = Path.Combine(work, "str.cfg");
        File.WriteAllText(sp, "[S]\n# Setting type: String\n# Default value: \nV = a\\nb \\\"q\\\"\nP = C:\\Games\\x\n");
        var ss = new FileConfigSource(sp);
        var v = ss.AllSettings().First(s => s.Key == "V");
        Check(v.Value == "a\nb \"q\"", "unescaped string value");
        Check(ss.TrySetValue(v, "line1\nsays \"hi\"", false) && File.ReadAllText(sp).Contains("V = line1\\nsays \\\"hi\\\""), "escaped on write");

        // Missing file.
        File.Delete(sp);
        Check(ss.TrySetValue(v, "x", false) == true && ss.Error != null, "deleted file reported: " + ss.Error);

        PanelLayout(fixtures);

        Console.WriteLine(_fail == 0 ? "ALL PASSED" : _fail + " FAILED");
        return _fail;
    }

    /// <summary>Moving, resizing and docking the panel with the mouse.</summary>
    static void PanelLayout(string fixtures)
    {
        var sc = new Scene(1280, 720, fixtures);
        var s = sc.Settings;
        var off = new Vec2(-1e5f, -1e5f);
        sc.Host.Open();
        for (var i = 0; i < 3; i++) sc.Frame(off);
        void Idle() { for (var i = 0; i < 30; i++) sc.Frame(off); } // past the double-click time
        void Drag(Vec2 from, Vec2 to)
        {
            Idle();
            sc.Frame(from); sc.Frame(from, true);
            for (var i = 1; i <= 10; i++) sc.Frame(from + (to - from) * (i / 10f), true);
            sc.Frame(to); sc.Frame(to);
        }
        var width = 0.35f * 1280f;

        Idle();
        sc.Frame(new Vec2(400, 8)); sc.Frame(new Vec2(400, 8), true); sc.Frame(new Vec2(402, 9), true); sc.Frame(new Vec2(402, 9)); sc.Frame(new Vec2(402, 9));
        Check(s.PanelDocked, "panel: a click on the title bar leaves it docked");
        Drag(new Vec2(400, 8), new Vec2(600, 100));
        Check(!s.PanelDocked && Math.Abs(s.PanelX * 1280f - 200f) < 2f && Math.Abs(s.PanelY * 720f - 92f) < 2f, "panel: dragging the title bar undocks and moves it");
        Drag(new Vec2(240, 100), new Vec2(340, 60));
        Check(Math.Abs(s.PanelX * 1280f - 300f) < 2f && Math.Abs(s.PanelY * 720f - 52f) < 2f, "panel: dragging a tab moves it");
        var (w0, h0) = (s.PanelWidth, s.PanelHeight);
        var corner = new Vec2(300f + width - 4f, 52f + h0 * 720f - 4f);
        Drag(corner, corner - new Vec2(80, 80));
        Check(s.PanelWidth < w0 && s.PanelHeight < h0, "panel: the corner grip resizes it");
        Drag(new Vec2(300f + 30f, 60f), new Vec2(4f, 60f));
        Check(s.PanelDocked, "panel: dropping it on the left edge docks it");
        s.PanelWidth = 0.35f;
        Idle();
        foreach (var down in new[] { true, false, true, false }) sc.Frame(new Vec2(400, 8), down);
        Check(!s.PanelDocked, "panel: double-clicking the title bar undocks it");
    }
}
