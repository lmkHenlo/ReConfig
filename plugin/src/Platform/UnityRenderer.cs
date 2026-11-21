using System;
using System.Collections.Generic;
using BepInEx.Logging;
using ReConfig.Overlay;
using ReConfig.UI;
using ReConfig.UI.Fonts;
using UnityEngine;
using UnityEngine.Rendering;

namespace ReConfig.Platform
{
    /// <summary>
    /// Draws the overlay's <see cref="DrawData"/> during OnGUI's repaint: one dynamic mesh, one atlas texture, Unity's
    /// built-in UI shader, and one draw call per clip rectangle (clipped by the viewport, like a scissor rectangle).
    /// </summary>
    /// <remarks>
    /// Colours. The overlay's colours are sRGB values, and ImGui-style blending expects them to land on the screen
    /// unchanged. In a linear-space project Unity may draw OnGUI onto a surface that encodes linear values to sRGB as
    /// it writes them (then the colours must be converted to linear first) or onto one that stores values as written
    /// (then they must not be: converting makes every dark tone about ten times darker, which is what Super Battle
    /// Golf 1.4.0's URP setup does). Which one can't be read from Unity's API reliably (<c>GL.sRGBWrite</c> reports
    /// true even when the surface has no sRGB format), so in Auto mode the renderer tests it: it draws two 4x4 grey
    /// squares (128) in the screen's left corners before the overlay, reads them back, and picks Linear if they read
    /// about 188 (encoded) or Gamma if they read about 128. The test runs when the overlay first draws and again after
    /// a resolution change; the squares are covered by the game's next frame.
    /// </remarks>
    internal sealed class UnityRenderer : IDisposable
    {
        private static readonly string[] ShaderNames = { "UI/Default", "GUI/Text Shader", "Sprites/Default" };
        private const string GammaFlag = "_UIVertexColorAlwaysGammaSpace";
        private const byte ProbeValue = 128;
        private const int ProbeSize = 4;

        private readonly ManualLogSource _log;
        private readonly List<List<int>> _indexLists = new List<List<int>>();
        private bool _projectLinear;
        private bool _hasGammaFlag;
        private bool? _linearOutput;
        private Material _probeMaterial;
        private Mesh _probeMesh;
        private Texture2D _readback;
        private bool? _probeEncodes;
        private int _probeWidth, _probeHeight;
        private string _probeNote;

        public UnityRenderer(ManualLogSource log)
        {
            _log = log;
        }

        /// <summary>The colour handling asked for in the settings.</summary>
        public OverlayColorSpace Requested { get; set; }

        /// <summary>What the renderer does with colours right now, and why.</summary>
        public string ColorSpaceStatus { get; private set; } = "Not drawn yet.";

        private Material _material;
        private Texture2D _texture;
        private int _uploadedVersion = -1;
        private Mesh _mesh;
        private readonly List<Vector3> _positions = new List<Vector3>();
        private readonly List<Color32> _colors = new List<Color32>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private byte[] _rgba = new byte[0];
        private bool _convertToLinear;
        private readonly byte[] _toLinear = new byte[256];

        public string ShaderName { get; private set; }

        public bool Init(out string error)
        {
            error = null;
            Shader shader = null;
            foreach (var name in ShaderNames)
            {
                shader = Shader.Find(name);
                if (shader != null)
                {
                    ShaderName = name;
                    break;
                }
            }
            if (shader == null)
            {
                error = "none of the shaders " + string.Join(", ", ShaderNames) + " is in the game";
                return false;
            }
            _material = new Material(shader) { name = "ReConfig Overlay", hideFlags = HideFlags.HideAndDontSave };
            // Always on top of whatever depth the frame left behind.
            _material.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);

            // How colours reach the screen is decided when drawing starts (ResolveColorSpace).
            _projectLinear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            _hasGammaFlag = _material.HasProperty(GammaFlag);
            for (var i = 0; i < 256; i++)
                _toLinear[i] = (byte)Math.Round(SrgbToLinear(i / 255.0) * 255.0);

            _mesh = new Mesh { name = "ReConfig Overlay", hideFlags = HideFlags.HideAndDontSave };
            _mesh.MarkDynamic();
            return true;
        }

        private void Upload(FontAtlas atlas)
        {
            if (_texture == null || _texture.width != atlas.Width || _texture.height != atlas.Height)
            {
                if (_texture != null) UnityEngine.Object.Destroy(_texture);
                _texture = new Texture2D(atlas.Width, atlas.Height, TextureFormat.RGBA32, false, true)
                {
                    name = "ReConfig Font Atlas",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                _material.mainTexture = _texture;
            }
            var n = atlas.Width * atlas.Height;
            if (_rgba.Length != n * 4) _rgba = new byte[n * 4];
            var px = atlas.Pixels;
            // Unity's texture rows go bottom-up; flip so atlas row 0 is the top (V is flipped in Render too).
            for (var y = 0; y < atlas.Height; y++)
            {
                var src = y * atlas.Width;
                var dst = (atlas.Height - 1 - y) * atlas.Width * 4;
                for (var x = 0; x < atlas.Width; x++)
                {
                    _rgba[dst++] = 255;
                    _rgba[dst++] = 255;
                    _rgba[dst++] = 255;
                    _rgba[dst++] = px[src + x];
                }
            }
            _texture.LoadRawTextureData(_rgba);
            _texture.Apply(false, false);
            _uploadedVersion = atlas.Version;
        }

        /// <summary>The sRGB transfer function (what Mathf.GammaToLinearSpace computes).</summary>
        private static double SrgbToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

        /// <summary>Call only inside OnGUI when Event.current.type is Repaint.</summary>
        public void Render(DrawData dd)
        {
            if (_material == null || dd.Cmds.Count == 0) return;
            if (dd.Atlas.Version != _uploadedVersion || _texture == null) Upload(dd.Atlas);
            ResolveColorSpace();

            _positions.Clear();
            _colors.Clear();
            _uvs.Clear();
            for (var i = 0; i < dd.VtxCount; i++)
            {
                var v = dd.Vtx[i];
                _positions.Add(new Vector3(v.X, v.Y, 0f));
                _uvs.Add(new Vector2(v.U, 1f - v.V));
                var c = v.Col;
                byte r = (byte)(c & 0xFF), g = (byte)((c >> 8) & 0xFF), b = (byte)((c >> 16) & 0xFF), a = (byte)(c >> 24);
                if (_convertToLinear)
                {
                    r = _toLinear[r];
                    g = _toLinear[g];
                    b = _toLinear[b];
                }
                _colors.Add(new Color32(r, g, b, a));
            }

            _mesh.Clear(true);
            _mesh.indexFormat = dd.VtxCount > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _mesh.SetVertices(_positions);
            _mesh.SetColors(_colors);
            _mesh.SetUVs(0, _uvs);
            _mesh.subMeshCount = dd.Cmds.Count;
            // One reused index list per draw command (SetTriangles with a list works back to Unity 2017.3; the
            // array-slice overload of SetIndices needs 2019.3).
            while (_indexLists.Count < dd.Cmds.Count) _indexLists.Add(new List<int>());
            for (var i = 0; i < dd.Cmds.Count; i++)
            {
                var cmd = dd.Cmds[i];
                var list = _indexLists[i];
                list.Clear();
                for (int k = cmd.IdxOffset, end = cmd.IdxOffset + cmd.IdxCount; k < end; k++) list.Add(dd.Idx[k]);
                _mesh.SetTriangles(list, i, false, 0);
            }
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(100000f, 100000f, 1f));

            var screenW = Screen.width;
            var screenH = Screen.height;
            GL.PushMatrix();
            try
            {
                for (var i = 0; i < dd.Cmds.Count; i++)
                {
                    var clip = dd.Cmds[i].Clip;
                    var x0 = Mathf.Clamp(Mathf.Round(clip.X0), 0f, screenW);
                    var y0 = Mathf.Clamp(Mathf.Round(clip.Y0), 0f, screenH);
                    var x1 = Mathf.Clamp(Mathf.Round(clip.X1), 0f, screenW);
                    var y1 = Mathf.Clamp(Mathf.Round(clip.Y1), 0f, screenH);
                    if (x1 <= x0 || y1 <= y0) continue;
                    // The viewport is the clip rectangle; the pixel matrix maps the same rectangle onto it.
                    GL.Viewport(new Rect(x0, screenH - y1, x1 - x0, y1 - y0));
                    GL.LoadPixelMatrix(x0, x1, y1, y0);
                    _material.SetPass(0);
                    Graphics.DrawMeshNow(_mesh, Matrix4x4.identity, i);
                }
            }
            finally
            {
                GL.Viewport(new Rect(0f, 0f, screenW, screenH));
                GL.PopMatrix();
            }
        }

        // ============================================================================================ Colour space

        /// <summary>Runs the screen test again the next time Auto mode draws.</summary>
        public void Retest()
        {
            _probeEncodes = null;
            _probeNote = null;
        }

        /// <summary>Picks Gamma or Linear output for this frame and sets the material up for it.</summary>
        private void ResolveColorSpace()
        {
            bool linear;
            string status;
            if (!_projectLinear)
            {
                linear = false;
                status = "Gamma: the game renders in gamma space, so colours are drawn unchanged.";
            }
            else if (Requested == OverlayColorSpace.Gamma)
            {
                linear = false;
                status = "Gamma (chosen in the settings): colours are drawn unchanged.";
            }
            else if (Requested == OverlayColorSpace.Linear)
            {
                linear = true;
                status = "Linear (chosen in the settings): colours are converted to linear.";
            }
            else
            {
                if (_probeEncodes == null && _probeNote == null || _probeWidth != Screen.width || _probeHeight != Screen.height)
                    Probe();
                linear = _probeEncodes == true;
                status = (linear ? "Linear (automatic): colours are converted to linear. " : "Gamma (automatic): colours are drawn unchanged. ") + _probeNote;
            }
            ColorSpaceStatus = status;
            if (_linearOutput == linear) return;

            _linearOutput = linear;
            // The UI shader can do the conversion itself (Unity 2022.2+); otherwise it's done per vertex.
            if (_hasGammaFlag) _material.SetFloat(GammaFlag, linear ? 1f : 0f);
            _convertToLinear = linear && !_hasGammaFlag;
            _log?.LogInfo("Overlay colours: " + status);
        }

        /// <summary>Draws grey squares in the screen's left corners and reads them back to see if the surface encodes to sRGB.</summary>
        private void Probe()
        {
            var w = Screen.width;
            var h = Screen.height;
            _probeWidth = w;
            _probeHeight = h;
            _probeEncodes = null;
            try
            {
                if (_probeMaterial == null)
                {
                    _probeMaterial = new Material(_material.shader) { name = "ReConfig Colour Test", hideFlags = HideFlags.HideAndDontSave };
                    _probeMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
                    _probeMaterial.mainTexture = Texture2D.whiteTexture;
                    // Unchanged colours: what the surface does to them is what's being measured.
                    if (_hasGammaFlag) _probeMaterial.SetFloat(GammaFlag, 0f);
                }
                if (_probeMesh != null) UnityEngine.Object.Destroy(_probeMesh);
                _probeMesh = MakeProbeMesh(h);
                if (_readback == null)
                    _readback = new Texture2D(2 * ProbeSize, ProbeSize, TextureFormat.RGBA32, false, true) { name = "ReConfig Colour Test", hideFlags = HideFlags.HideAndDontSave };

                GL.PushMatrix();
                try
                {
                    GL.Viewport(new Rect(0f, 0f, w, h));
                    GL.LoadPixelMatrix(0f, w, h, 0f);
                    _probeMaterial.SetPass(0);
                    Graphics.DrawMeshNow(_probeMesh, Matrix4x4.identity);
                }
                finally
                {
                    GL.PopMatrix();
                }

                // Both corners hold a square, so the result doesn't depend on which way up the surface is read.
                _readback.ReadPixels(new Rect(0f, 0f, ProbeSize, ProbeSize), 0, 0, false);
                _readback.ReadPixels(new Rect(0f, h - ProbeSize, ProbeSize, ProbeSize), ProbeSize, 0, false);
                var px = _readback.GetPixels32();
                var a = px[(ProbeSize / 2) * 2 * ProbeSize + ProbeSize / 2];
                var b = px[(ProbeSize / 2) * 2 * ProbeSize + ProbeSize + ProbeSize / 2];
                var encodes = Classify(a) ?? Classify(b);
                var read = "(test read " + Describe(a) + " / " + Describe(b) + " for " + ProbeValue + ")";
                if (encodes.HasValue)
                {
                    _probeEncodes = encodes;
                    _probeNote = (encodes.Value ? "The screen converts colours to sRGB as it stores them " : "The screen stores colours as written ") + read + ".";
                }
                else
                {
                    _probeNote = "The screen test was inconclusive " + read + ". If the overlay looks washed out, set ColorSpace to Linear.";
                    _log?.LogWarning("Overlay colours: " + _probeNote);
                }
            }
            catch (Exception e)
            {
                _probeNote = "The screen couldn't be tested (" + e.Message + "). If the overlay looks washed out, set ColorSpace to Linear.";
                _log?.LogWarning("Overlay colours: " + _probeNote);
            }
        }

        /// <summary>True if a grey test pixel came back sRGB-encoded (about 188), false if unchanged (about 128), null if it isn't the test grey.</summary>
        internal static bool? Classify(Color32 c)
        {
            int max = Math.Max(c.r, Math.Max(c.g, c.b)), min = Math.Min(c.r, Math.Min(c.g, c.b));
            if (max - min > 12) return null;
            if (c.r >= 108 && c.r <= 148) return false;
            if (c.r >= 168 && c.r <= 208) return true;
            return null;
        }

        private static string Describe(Color32 c) => c.r == c.g && c.g == c.b ? c.r.ToString() : c.r + "," + c.g + "," + c.b;

        private static Mesh MakeProbeMesh(float h)
        {
            var mesh = new Mesh { name = "ReConfig Colour Test", hideFlags = HideFlags.HideAndDontSave };
            const float s = ProbeSize;
            // Top-left and bottom-left squares; the pixel matrix is top-down, like the overlay's.
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(0, 0, 0), new Vector3(s, 0, 0), new Vector3(s, s, 0), new Vector3(0, s, 0),
                new Vector3(0, h - s, 0), new Vector3(s, h - s, 0), new Vector3(s, h, 0), new Vector3(0, h, 0),
            });
            var grey = new Color32(ProbeValue, ProbeValue, ProbeValue, 255);
            mesh.SetColors(new List<Color32> { grey, grey, grey, grey, grey, grey, grey, grey });
            var uv = new Vector2(0.5f, 0.5f);
            mesh.SetUVs(0, new List<Vector2> { uv, uv, uv, uv, uv, uv, uv, uv });
            mesh.SetIndices(new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, MeshTopology.Triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(100000f, 100000f, 1f));
            return mesh;
        }

        public void Dispose()
        {
            if (_probeMesh != null) UnityEngine.Object.Destroy(_probeMesh);
            if (_probeMaterial != null) UnityEngine.Object.Destroy(_probeMaterial);
            if (_readback != null) UnityEngine.Object.Destroy(_readback);
            _probeMesh = null;
            _probeMaterial = null;
            _readback = null;
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_texture != null) UnityEngine.Object.Destroy(_texture);
            if (_material != null) UnityEngine.Object.Destroy(_material);
            _mesh = null;
            _texture = null;
            _material = null;
        }
    }
}
