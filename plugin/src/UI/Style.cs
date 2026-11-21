namespace ReConfig.UI
{
    public enum StyleCol
    {
        Text,
        TextDisabled,
        WindowBg,
        ChildBg,
        PopupBg,
        Border,
        FrameBg,
        FrameBgHovered,
        FrameBgActive,
        TitleBg,
        TitleBgActive,
        TitleBgCollapsed,
        ScrollbarBg,
        ScrollbarGrab,
        ScrollbarGrabHovered,
        ScrollbarGrabActive,
        CheckMark,
        SliderGrab,
        SliderGrabActive,
        Button,
        ButtonHovered,
        ButtonActive,
        Header,
        HeaderHovered,
        HeaderActive,
        Separator,
        SeparatorHovered,
        SeparatorActive,
        Tab,
        TabHovered,
        TabSelected,
        TabSelectedOverline,
        TabDimmed,
        TabDimmedSelected,
        PlotHistogram,
        TextSelectedBg,
        Count,
    }

    /// <summary>
    /// Sizes and colours. The defaults are Dear ImGui's metrics with ReShade's changes (no rounding except tabs,
    /// no window border) and ReShade's default colour scheme ("StyleIndex 2"), with the accent recoloured.
    /// </summary>
    public sealed class Style
    {
        /// <summary>ReShade's accent colour, ImColor(100, 150, 240).</summary>
        public static readonly uint ReShadeBlue = Col.Rgba(100, 150, 240);
        /// <summary>
        /// The red that replaces it. A saturated red rather than ReShade's blue moved to a red hue (240, 100, 100,
        /// kept as <see cref="SoftRed"/>): at the alphas the style uses (0.44 for buttons, 0.58 for the title bar,
        /// 0.78 for slider grabs) over the 30 grey background, that one comes out a dull salmon.
        /// </summary>
        public static readonly uint DefaultAccent = Col.Rgba(213, 23, 23);
        /// <summary>ReShade's accent with only its hue changed to red: same lightness and saturation.</summary>
        public static readonly uint SoftRed = Col.Rgba(240, 100, 100);

        public float Alpha = 1f;
        public float DisabledAlpha = 0.6f;
        public Vec2 WindowPadding = new Vec2(8, 8);
        public Vec2 FramePadding = new Vec2(4, 3);
        public Vec2 ItemSpacing = new Vec2(8, 4);
        public Vec2 ItemInnerSpacing = new Vec2(4, 4);
        public float IndentSpacing = 21f;
        public float ScrollbarSize = 14f;
        public float ScrollbarPadding = 2f;
        public float GrabMinSize = 12f;
        public float WindowRounding;
        public float ChildRounding;
        public float PopupRounding;
        public float FrameRounding;
        public float ScrollbarRounding;
        public float GrabRounding;
        public float TabRounding = 5f;
        public float ChildBorderSize = 1f;
        public float PopupBorderSize = 1f;
        public float TabBarBorderSize = 1f;
        public float TabBarOverlineSize = 1f;
        public float HoverDelayShort = 0.15f;
        public float HoverStationaryDelay = 0.15f;

        public readonly uint[] Colors = new uint[(int)StyleCol.Count];

        public uint Accent { get; private set; }

        public Style()
        {
            SetColors(DefaultAccent);
        }

        /// <summary>Rounds every frame-like element, as ReShade's "Frame rounding" setting does.</summary>
        public void SetRounding(float r)
        {
            FrameRounding = WindowRounding = ChildRounding = PopupRounding = ScrollbarRounding = GrabRounding = TabRounding = r;
            if (r <= 0f) TabRounding = 5f; // ReShade leaves ImGui's tab rounding alone at 0.
        }

        public void SetColors(uint accent)
        {
            Accent = accent;
            int ar = Col.R(accent), ag = Col.G(accent), ab = Col.B(accent);
            uint A(float a) => Col.Rgba(ar, ag, ab, (int)(a * 255f + 0.5f));
            uint Gray(int v, float a) => Col.Rgba(v, v, v, (int)(a * 255f + 0.5f));

            var c = Colors;
            c[(int)StyleCol.Text] = Gray(220, 1f);
            c[(int)StyleCol.TextDisabled] = Gray(220, 0.58f);
            c[(int)StyleCol.WindowBg] = Gray(30, 1f);
            c[(int)StyleCol.ChildBg] = Gray(40, 0f);
            c[(int)StyleCol.Border] = Gray(220, 0.30f);
            c[(int)StyleCol.FrameBg] = Gray(40, 1f);
            c[(int)StyleCol.FrameBgHovered] = A(0.470588f);
            c[(int)StyleCol.FrameBgActive] = A(0.588235f);
            c[(int)StyleCol.TitleBg] = A(0.45f);
            c[(int)StyleCol.TitleBgCollapsed] = A(0.35f);
            c[(int)StyleCol.TitleBgActive] = A(0.58f);
            c[(int)StyleCol.ScrollbarBg] = Gray(40, 1f);
            c[(int)StyleCol.ScrollbarGrab] = A(0.31f);
            c[(int)StyleCol.ScrollbarGrabHovered] = A(0.78f);
            c[(int)StyleCol.ScrollbarGrabActive] = A(1f);
            c[(int)StyleCol.PopupBg] = Gray(30, 0.92f);
            c[(int)StyleCol.CheckMark] = A(0.80f);
            c[(int)StyleCol.SliderGrab] = A(0.784314f);
            c[(int)StyleCol.SliderGrabActive] = A(1f);
            c[(int)StyleCol.Button] = A(0.44f);
            c[(int)StyleCol.ButtonHovered] = A(0.86f);
            c[(int)StyleCol.ButtonActive] = A(1f);
            c[(int)StyleCol.Header] = A(0.76f);
            c[(int)StyleCol.HeaderHovered] = A(0.86f);
            c[(int)StyleCol.HeaderActive] = A(1f);
            c[(int)StyleCol.Separator] = Gray(220, 0.32f);
            c[(int)StyleCol.SeparatorHovered] = Gray(220, 0.78f);
            c[(int)StyleCol.SeparatorActive] = Gray(220, 1f);
            c[(int)StyleCol.Tab] = c[(int)StyleCol.Button];
            c[(int)StyleCol.TabSelected] = c[(int)StyleCol.ButtonActive];
            c[(int)StyleCol.TabSelectedOverline] = c[(int)StyleCol.ButtonActive];
            c[(int)StyleCol.TabHovered] = c[(int)StyleCol.ButtonHovered];
            c[(int)StyleCol.TabDimmed] = Col.Lerp(c[(int)StyleCol.Tab], c[(int)StyleCol.TitleBg], 0.80f);
            c[(int)StyleCol.TabDimmedSelected] = Col.Lerp(c[(int)StyleCol.TabSelected], c[(int)StyleCol.TitleBg], 0.40f);
            c[(int)StyleCol.PlotHistogram] = Gray(220, 0.63f);
            c[(int)StyleCol.TextSelectedBg] = A(0.43f);
        }

        /// <summary>ReShade's message colours.</summary>
        public static readonly uint ColorRed = Col.Rgba(240, 100, 100);
        public static readonly uint ColorYellow = Col.Rgba(204, 204, 0);
        public static readonly uint ColorGreen = Col.Rgba(100, 200, 100);
    }
}
