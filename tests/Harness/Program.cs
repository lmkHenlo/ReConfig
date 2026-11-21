using System;
using System.Collections.Generic;
using System.IO;
using ReConfig.Config;
using ReConfig.Overlay;
using ReConfig.UI;
using ReConfig.UI.Fonts;

public static class Program
{
    public static int Main(string[] args)
    {
        var mode = args.Length > 0 ? args[0] : "test";
        var here = AppContext.BaseDirectory;
        var fixtures = Path.Combine(here, "Fixtures");
        switch (mode)
        {
            case "test":
                return Tests.Run(fixtures);
            case "render":
            {
                var cfg = args.Length > 1 ? args[1] : fixtures;
                var outDir = args.Length > 2 ? args[2] : Path.Combine(Directory.GetCurrentDirectory(), "out");
                Directory.CreateDirectory(outDir);
                Render(cfg, outDir);
                return 0;
            }
        }
        Console.WriteLine("usage: Harness test | render [configFolder] [outFolder]");
        return 2;
    }

    private static void Render(string cfg, string outDir)
    {
        var off = new Vec2(-1e5f, -1e5f);
        foreach (var size in new[] { new Vec2(1280, 720), new Vec2(2560, 1440) })
        {
            var sc = new Scene((int)size.X, (int)size.Y, cfg);
            sc.Host.Open();
            DrawData dd = null;
            for (var i = 0; i < 3; i++) dd = sc.Frame(off);
            var path = Path.Combine(outDir, "home_" + size.X + "x" + size.Y + ".png");
            sc.Save(dd, path);
            Console.WriteLine("Wrote " + path);
        }
        var splash = new Scene(1280, 200, cfg);
        splash.Host.ShowSplash(0, 10);
        DrawData d2 = null;
        for (var i = 0; i < 3; i++) d2 = splash.Frame(off);
        splash.Save(d2, Path.Combine(outDir, "splash.png"));
        Console.WriteLine("Wrote " + Path.Combine(outDir, "splash.png"));
    }
}

public sealed class FakeSettings : IOverlaySettings
{
    public string OverlayKey { get; set; } = "End";
    public bool ShowSplash { get; set; } = true;
    public bool ShowDescriptions { get; set; }
    public bool ShowAdvanced { get; set; }
    public float FontScale { get; set; }
    public float Alpha { get; set; } = 1f;
    public float FrameRounding { get; set; }
    public string AccentColor { get; set; } = "D51717FF";
    public float PanelWidth { get; set; } = 0.35f;
    public bool PanelDocked { get; set; } = true;
    public float PanelX { get; set; } = 0.1f;
    public float PanelY { get; set; } = 0.1f;
    public float PanelHeight { get; set; } = 0.75f;
    public float EditorHeight { get; set; }
    public OverlayColorSpace ColorSpace { get; set; }
    public OverlayInputBlocking InputBlocking { get; set; }
}

public sealed class FakePlatform : IOverlayPlatform
{
    public void OpenPath(string path) => Console.WriteLine("open " + path);
    public string ModVersion => "test";
    public string GameDescription => "Harness (no game)";
    public string BepInExVersion => "-";
    public bool InputBlockingWorks => true;
    public string InputBlockingStatus => "Harness: nothing to block.";
    public string ColorSpaceStatus => "Gamma (harness): colours are drawn unchanged.";
}

/// <summary>One overlay instance fed with fake input, drawing into memory.</summary>
public sealed class Scene
{
    public readonly Gui Gui;
    public readonly OverlayHost Host;
    public readonly ConfigCatalog Catalog;
    public readonly FakeSettings Settings = new FakeSettings();
    public readonly LogBuffer Log = new LogBuffer();
    public readonly int W, H;
    private float _fontSize;
    private readonly List<FontSource> _sources;

    public Scene(int w, int h, string cfgDir)
    {
        W = w;
        H = h;
        Gui = new Gui(new FontAtlas());
        Gui.IO.DisplaySize = new Vec2(w, h);
        Catalog = new ConfigCatalog(cfgDir, null);
        Catalog.Rescan();
        Host = new OverlayHost(Gui, Catalog, Settings, new FakePlatform(), Log);
        Log.Add(LogLevel.Info, "Harness", "A log line.");
        Log.Add(LogLevel.Warning, "Harness", "A warning.");
        _sources = Fonts();
    }

    private static List<FontSource> Fonts()
    {
        var res = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../plugin/res"));
        if (!Directory.Exists(res)) res = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "../../plugin/res"));
        var list = new List<FontSource>
        {
            new FontSource { Face = TrueTypeFont.Load(File.ReadAllBytes(Path.Combine(res, "ProggyClean.ttf")), 0, out _), GlyphOffsetY = 1f },
            new FontSource { Face = TrueTypeFont.Load(File.ReadAllBytes(Path.Combine(res, "forkawesome-webfont.ttf")), 0, out _), First = Icons.First, Last = Icons.Last },
        };
        foreach (var f in new[] { @"C:\Windows\Fonts\segoeui.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf" })
        {
            if (!File.Exists(f)) continue;
            var face = TrueTypeFont.Load(File.ReadAllBytes(f), 0, out _);
            if (face != null) { list.Add(new FontSource { Face = face }); break; }
        }
        return list;
    }

    public DrawData Frame(Vec2 mouse, bool down = false)
    {
        var size = Host.TargetFontSize(H);
        if (size != _fontSize)
        {
            Gui.SetFont(new Font(Gui.Atlas, _sources, size));
            _fontSize = size;
        }
        Gui.IO.MousePos = mouse;
        Gui.IO.MouseDown[0] = down;
        Gui.NewFrame();
        Host.Frame(Gui.Time);
        return Gui.Render();
    }

    public void Save(DrawData dd, string path)
    {
        var r = new SoftRaster(W, H, Col.Rgba(96, 140, 86));
        r.Draw(dd);
        r.SavePng(path);
    }
}
