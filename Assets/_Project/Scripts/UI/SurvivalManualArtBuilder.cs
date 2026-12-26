using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Generates crisp procedural icons and illustrated Survival Manual cards
/// styled in the Backrooms phosphor-amber / VHS found-footage palette.
/// All textures are cached in memory for zero-allocation runtime reuse.
/// </summary>
public static class SurvivalManualArtBuilder
{
    private static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
    private static Texture2D _cachedSmilyRaw;

    private static readonly Color Phosphor = new Color(0.88f, 0.85f, 0.46f, 1f);
    private static readonly Color PhosphorSoft = new Color(0.88f, 0.85f, 0.46f, 0.45f);
    private static readonly Color Cream = new Color(0.95f, 0.94f, 0.84f, 1f);
    private static readonly Color Danger = new Color(0.88f, 0.28f, 0.22f, 1f);
    private static readonly Color Emerald = new Color(0.32f, 0.86f, 0.50f, 1f);
    private static readonly Color CyanWater = new Color(0.40f, 0.78f, 0.90f, 1f);
    private static readonly Color DarkBg = new Color(0.05f, 0.06f, 0.03f, 1f);
    private static readonly Color WallYellow = new Color(0.36f, 0.33f, 0.14f, 1f);
    private static readonly Color WallDark = new Color(0.20f, 0.18f, 0.08f, 1f);
    private static readonly Color Carpet = new Color(0.14f, 0.13f, 0.06f, 1f);

    // -------------------------------------------------------------------------
    // PUBLIC ICON & ILLUSTRATION ACCESSORS
    // -------------------------------------------------------------------------

    public static Texture2D GetSmilyFaceTexture()
    {
        if (_cachedSmilyRaw != null) return _cachedSmilyRaw;

        _cachedSmilyRaw = Resources.Load<Texture2D>("SmilyFace");
        if (_cachedSmilyRaw != null) return _cachedSmilyRaw;

        string[] candidatePaths =
        {
            System.IO.Path.Combine(Application.dataPath, "_Project/UI/Resources/SmilyFace.png"),
            System.IO.Path.Combine(Application.dataPath, "SmilyFace.png")
        };

        foreach (string p in candidatePaths)
        {
            if (System.IO.File.Exists(p))
            {
                byte[] bytes = System.IO.File.ReadAllBytes(p);
                Texture2D loaded = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (loaded.LoadImage(bytes))
                {
                    loaded.name = "SmilyFace_Loaded";
                    _cachedSmilyRaw = loaded;
                    return _cachedSmilyRaw;
                }
            }
        }

        return null;
    }

    public static Texture2D GetAudioIcon()
    {
        if (Cache.TryGetValue("icon_audio", out Texture2D tex) && tex != null) return tex;

        tex = NewIconTex("Icon_Audio");
        for (int y = 23; y <= 41; y++)
            for (int x = 11; x <= 21; x++)
                SetPx(tex, x, y, Phosphor);

        for (int x = 22; x <= 35; x++)
        {
            float t = (x - 22f) / 13f;
            int halfH = Mathf.RoundToInt(Mathf.Lerp(9f, 20f, t));
            for (int y = 32 - halfH; y <= 32 + halfH; y++)
                SetPx(tex, x, y, Phosphor);
        }

        // Sound waves
        DrawArc(tex, 35, 32, 10, -45f, 45f, 3, Cream);
        DrawArc(tex, 35, 32, 18, -50f, 50f, 3, PhosphorSoft);

        tex.Apply(false, true);
        Cache["icon_audio"] = tex;
        return tex;
    }

    public static Texture2D GetGraphicsIcon()
    {
        if (Cache.TryGetValue("icon_graphics", out Texture2D tex) && tex != null) return tex;

        tex = NewIconTex("Icon_Graphics");
        // Monitor frame
        DrawRectOutline(tex, 8, 18, 48, 36, 3, Phosphor);
        FillRect(tex, 27, 11, 10, 7, Phosphor);
        FillRect(tex, 19, 8, 26, 4, Phosphor);

        // Eye / camera lens inside monitor
        DrawCircleOutline(tex, 32, 36, 10, 2, Cream);
        FillCircle(tex, 32, 36, 4, Phosphor);

        tex.Apply(false, true);
        Cache["icon_graphics"] = tex;
        return tex;
    }

    public static Texture2D GetControlsIcon()
    {
        if (Cache.TryGetValue("icon_controls", out Texture2D tex) && tex != null) return tex;

        tex = NewIconTex("Icon_Controls");
        // WASD keycap cluster
        DrawRectOutline(tex, 24, 36, 16, 16, 2, Phosphor); // W
        FillRect(tex, 29, 41, 6, 6, Cream);

        DrawRectOutline(tex, 6, 16, 16, 16, 2, Phosphor);  // A
        FillRect(tex, 11, 21, 6, 6, PhosphorSoft);

        DrawRectOutline(tex, 24, 16, 16, 16, 2, Phosphor); // S
        FillRect(tex, 29, 21, 6, 6, PhosphorSoft);

        DrawRectOutline(tex, 42, 16, 16, 16, 2, Phosphor); // D
        FillRect(tex, 47, 21, 6, 6, PhosphorSoft);

        tex.Apply(false, true);
        Cache["icon_controls"] = tex;
        return tex;
    }

    public static Texture2D GetManualIcon()
    {
        if (Cache.TryGetValue("icon_manual", out Texture2D tex) && tex != null) return tex;

        tex = NewIconTex("Icon_Manual");
        // Open survival dossier book
        DrawRectOutline(tex, 8, 12, 24, 40, 3, Phosphor);
        DrawRectOutline(tex, 32, 12, 24, 40, 3, Phosphor);

        // Text lines on pages
        FillRect(tex, 13, 42, 14, 3, Cream);
        FillRect(tex, 13, 35, 14, 2, PhosphorSoft);
        FillRect(tex, 13, 29, 11, 2, PhosphorSoft);
        FillRect(tex, 13, 23, 14, 2, PhosphorSoft);

        // Danger symbol / entity icon on right page
        DrawCircleOutline(tex, 44, 35, 6, 2, Danger);
        FillRect(tex, 43, 33, 2, 5, Danger);
        FillRect(tex, 37, 20, 14, 2, PhosphorSoft);

        tex.Apply(false, true);
        Cache["icon_manual"] = tex;
        return tex;
    }

    public static Texture2D GetChalkIcon()
    {
        if (Cache.TryGetValue("icon_chalk", out Texture2D tex) && tex != null) return tex;

        tex = NewIconTex("Icon_Chalk");

        // Chunky angled cylindrical chalk stick (no crossguard/X so it never looks like a sword)
        // Outer shadow/outline along the stick
        DrawLine(tex, 18, 22, 48, 52, 16, new Color(0.20f, 0.22f, 0.16f, 0.95f));

        // Main white/cream chalk cylinder body
        DrawLine(tex, 19, 23, 47, 51, 13, Cream);
        // Subtle 3D shading along lower-right edge of the cylinder
        DrawLine(tex, 21, 21, 49, 49, 5, new Color(0.76f, 0.74f, 0.64f, 0.95f));

        // Paper sleeve / wrapper band around the middle of the chalk stick
        DrawLine(tex, 28, 32, 41, 45, 13, Phosphor);
        DrawLine(tex, 30, 34, 39, 43, 9, new Color(0.28f, 0.26f, 0.12f, 0.95f));

        // Rounded chalk top end-cap highlight
        FillCircle(tex, 47, 51, 5, Color.white);

        // Worn chalk writing tip at bottom-left
        FillCircle(tex, 17, 21, 5, Color.white);
        FillRect(tex, 13, 17, 6, 5, Cream);

        // Chalk writing stroke / dusty dashed trail left on the surface below the tip
        DrawLine(tex, 10, 13, 28, 11, 4, Color.white);
        DrawLine(tex, 33, 11, 44, 12, 4, Cream);
        DrawLine(tex, 49, 12, 55, 13, 3, PhosphorSoft);

        // Chalk dust specks around the tip
        FillRect(tex, 10, 19, 3, 3, Color.white);
        FillRect(tex, 23, 15, 2, 2, Cream);
        FillRect(tex, 15, 9, 2, 2, Phosphor);
        FillRect(tex, 30, 16, 2, 2, Cream);

        tex.Apply(false, true);
        Cache["icon_chalk"] = tex;
        return tex;
    }

    // -------------------------------------------------------------------------
    // VISUAL SURVIVAL MANUAL ILLUSTRATIONS (320 x 200)
    // -------------------------------------------------------------------------

    public static Texture2D GetEntityEscapeImage()
    {
        if (Cache.TryGetValue("manual_escape", out Texture2D tex) && tex != null) return tex;

        tex = NewIllustrationTex("Manual_EntityEscape");
        DrawBackroomsCorridorBg(tex);

        // Bacteria towering wire-limbed entity silhouette on the left
        FillCircle(tex, 86, 136, 12, Color.black);
        FillCircle(tex, 83, 137, 2, Danger);
        FillCircle(tex, 90, 137, 2, Danger);
        DrawLine(tex, 86, 124, 84, 78, 5, Color.black);
        DrawLine(tex, 84, 118, 60, 88, 3, Color.black);
        DrawLine(tex, 84, 118, 112, 92, 3, Color.black);
        DrawLine(tex, 84, 78, 72, 32, 4, Color.black);
        DrawLine(tex, 84, 78, 98, 32, 4, Color.black);

        // Crossed-out flashlight beam on bottom-left (Keep Light OFF!)
        FillRect(tex, 135, 36, 26, 12, Phosphor);
        DrawLine(tex, 161, 42, 208, 62, 2, new Color(1f, 0.95f, 0.6f, 0.45f));
        DrawLine(tex, 161, 42, 208, 22, 2, new Color(1f, 0.95f, 0.6f, 0.45f));
        // Red X over flashlight
        DrawLine(tex, 136, 26, 174, 58, 4, Danger);
        DrawLine(tex, 136, 58, 174, 26, 4, Danger);

        // Corner evasion path diagram on right side (2 sharp 90-degree turns)
        DrawRectOutline(tex, 198, 72, 102, 108, 2, PhosphorSoft);
        FillRect(tex, 224, 102, 24, 48, WallDark);
        FillRect(tex, 266, 74, 32, 36, WallDark);

        // Glowing green escape path taking 2 sharp turns
        DrawLine(tex, 212, 86, 212, 164, 4, Emerald);
        DrawLine(tex, 212, 164, 282, 164, 4, Emerald);
        DrawLine(tex, 282, 164, 282, 122, 4, Emerald);
        // Arrow head
        DrawLine(tex, 282, 122, 274, 132, 3, Emerald);
        DrawLine(tex, 282, 122, 290, 132, 3, Emerald);

        ApplyCRTFrame(tex, Phosphor);
        tex.Apply(false, true);
        Cache["manual_escape"] = tex;
        return tex;
    }

    public static Texture2D GetSmilyFaceCardImage()
    {
        if (Cache.TryGetValue("manual_smily", out Texture2D tex) && tex != null) return tex;

        tex = NewIllustrationTex("Manual_SmilyFace");
        FillRect(tex, 0, 0, tex.width, tex.height, new Color(0.03f, 0.03f, 0.03f, 1f));

        Texture2D rawSmily = GetSmilyFaceTexture();
        if (rawSmily != null)
        {
            CompositeReadable(tex, rawSmily, 24, 16, 168, 168);
        }
        else
        {
            // Fallback glowing eyes & smile
            FillCircle(tex, 78, 130, 16, Cream);
            FillCircle(tex, 138, 130, 16, Cream);
            DrawArc(tex, 108, 104, 46, 200f, 340f, 7, Cream);
        }

        // Right side: fading phantom hallucination silhouette
        for (int y = 40; y <= 148; y++)
        {
            float fade = (y % 4 == 0) ? 0.15f : 0.45f;
            int w = (y > 125) ? 14 : 20;
            for (int x = 248 - w; x <= 248 + w; x++)
            {
                BlendPx(tex, x, y, new Color(0.75f, 0.75f, 0.75f, fade));
            }
        }
        // Phantom dissolve particles
        for (int i = 0; i < 24; i++)
        {
            int px = 225 + (i * 17) % 60;
            int py = 45 + (i * 29) % 115;
            FillRect(tex, px, py, 3, 3, Danger);
        }

        ApplyCRTFrame(tex, Danger);
        tex.Apply(false, true);
        Cache["manual_smily"] = tex;
        return tex;
    }

    public static Texture2D GetVentHidingImage()
    {
        if (Cache.TryGetValue("manual_vent", out Texture2D tex) && tex != null) return tex;

        tex = NewIllustrationTex("Manual_VentHiding");
        // Wall + Carpet
        FillRect(tex, 0, 44, 320, 156, WallYellow);
        FillRect(tex, 0, 0, 320, 44, Carpet);
        FillRect(tex, 0, 42, 320, 5, WallDark);

        // Metal Vent Frame on left half
        FillRect(tex, 38, 48, 128, 92, new Color(0.10f, 0.11f, 0.11f, 1f));
        DrawRectOutline(tex, 38, 48, 128, 92, 5, new Color(0.55f, 0.57f, 0.54f, 1f));
        // Louvered grille slats
        for (int sy = 58; sy <= 128; sy += 12)
        {
            FillRect(tex, 46, sy, 112, 5, new Color(0.45f, 0.47f, 0.44f, 1f));
        }

        // Green arrow showing crawling inside + [E] badge
        DrawLine(tex, 182, 92, 138, 92, 4, Emerald);
        DrawLine(tex, 138, 92, 152, 102, 4, Emerald);
        DrawLine(tex, 138, 92, 152, 82, 4, Emerald);

        // Storage Locker on right side
        FillRect(tex, 210, 44, 72, 136, new Color(0.22f, 0.24f, 0.22f, 1f));
        DrawRectOutline(tex, 210, 44, 72, 136, 3, PhosphorSoft);
        for (int ly = 148; ly <= 164; ly += 6)
            FillRect(tex, 224, ly, 44, 3, Color.black);
        FillRect(tex, 270, 104, 5, 16, Phosphor);

        ApplyCRTFrame(tex, Phosphor);
        tex.Apply(false, true);
        Cache["manual_vent"] = tex;
        return tex;
    }

    public static Texture2D GetChalkMarksImage()
    {
        if (Cache.TryGetValue("manual_chalk", out Texture2D tex) && tex != null) return tex;

        tex = NewIllustrationTex("Manual_ChalkMarks");
        // Wall texture background
        FillRect(tex, 0, 32, 320, 168, WallYellow);
        FillRect(tex, 0, 0, 320, 32, Carpet);

        // 1. [X] Dead End / Danger
        DrawRectOutline(tex, 22, 58, 80, 104, 2, Danger);
        DrawLine(tex, 42, 84, 82, 136, 6, Cream);
        DrawLine(tex, 42, 136, 82, 84, 6, Cream);

        // 2. [->] Path / Direction
        DrawRectOutline(tex, 120, 58, 80, 104, 2, Phosphor);
        DrawLine(tex, 134, 110, 184, 110, 6, Cream);
        DrawLine(tex, 184, 110, 164, 130, 6, Cream);
        DrawLine(tex, 184, 110, 164, 90, 6, Cream);

        // 3. [V] Cleared / Visited
        DrawRectOutline(tex, 218, 58, 80, 104, 2, Emerald);
        DrawLine(tex, 236, 112, 252, 88, 6, Cream);
        DrawLine(tex, 252, 88, 282, 136, 6, Cream);

        ApplyCRTFrame(tex, Phosphor);
        tex.Apply(false, true);
        Cache["manual_chalk"] = tex;
        return tex;
    }

    public static Texture2D GetSanityAndWaterImage()
    {
        if (Cache.TryGetValue("manual_sanity", out Texture2D tex) && tex != null) return tex;

        tex = NewIllustrationTex("Manual_SanityAndWater");
        DrawBackroomsCorridorBg(tex);

        // Almond Water Bottle on left
        FillRect(tex, 54, 48, 44, 82, new Color(0.75f, 0.56f, 0.24f, 1f));
        FillRect(tex, 64, 130, 24, 18, new Color(0.85f, 0.75f, 0.50f, 1f));
        FillRect(tex, 62, 148, 28, 10, Danger); // Cap
        FillRect(tex, 58, 72, 36, 32, Cream);   // Label
        DrawLine(tex, 76, 80, 76, 96, 3, Emerald); // Plus sign
        DrawLine(tex, 68, 88, 84, 88, 3, Emerald);

        // Flooded Water Ripple Pool on right
        FillRect(tex, 135, 16, 165, 52, new Color(0.10f, 0.24f, 0.28f, 1f));
        DrawCircleOutline(tex, 218, 42, 14, 2, CyanWater);
        DrawCircleOutline(tex, 218, 42, 26, 2, new Color(0.40f, 0.78f, 0.90f, 0.65f));
        DrawCircleOutline(tex, 218, 42, 38, 2, Danger);

        // Sound waves radiating upwards from water splash
        DrawArc(tex, 218, 68, 24, 35f, 145f, 3, Danger);
        DrawArc(tex, 218, 68, 40, 35f, 145f, 3, Phosphor);

        ApplyCRTFrame(tex, Phosphor);
        tex.Apply(false, true);
        Cache["manual_sanity"] = tex;
        return tex;
    }

    // -------------------------------------------------------------------------
    // PIXEL DRAWING PRIMITIVES
    // -------------------------------------------------------------------------

    private static Texture2D NewIconTex(string name)
    {
        var t = new Texture2D(64, 64, TextureFormat.RGBA32, false)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        ClearTex(t);
        return t;
    }

    private static Texture2D NewIllustrationTex(string name)
    {
        var t = new Texture2D(320, 200, TextureFormat.RGBA32, false)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        FillRect(t, 0, 0, 320, 200, DarkBg);
        return t;
    }

    private static void DrawBackroomsCorridorBg(Texture2D tex)
    {
        // Floor
        FillRect(tex, 0, 0, 320, 56, Carpet);
        // Ceiling
        FillRect(tex, 0, 162, 320, 38, new Color(0.18f, 0.18f, 0.15f, 1f));
        // Ceiling fluorescent panels
        FillRect(tex, 54, 174, 64, 12, Cream);
        FillRect(tex, 198, 174, 64, 12, Cream);
        // Yellow walls
        FillRect(tex, 0, 56, 320, 106, WallYellow);
        FillRect(tex, 118, 64, 84, 90, WallDark); // Distant corridor depth
        FillRect(tex, 134, 72, 52, 74, DarkBg);
    }

    private static void ApplyCRTFrame(Texture2D tex, Color borderCol)
    {
        for (int y = 0; y < tex.height; y += 4)
        {
            for (int x = 0; x < tex.width; x++)
            {
                Color c = tex.GetPixel(x, y);
                c.r *= 0.88f;
                c.g *= 0.88f;
                c.b *= 0.88f;
                tex.SetPixel(x, y, c);
            }
        }
        DrawRectOutline(tex, 0, 0, tex.width, tex.height, 3, borderCol);
    }

    private static void CompositeReadable(Texture2D dst, Texture2D src, int dx, int dy, int dw, int dh)
    {
        Texture2D readable = src;
        bool createdTemp = false;

        if (!src.isReadable)
        {
            RenderTexture rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(src, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            readable = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false);
            readable.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            readable.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            createdTemp = true;
        }

        for (int y = 0; y < dh; y++)
        {
            int sy = Mathf.Clamp(Mathf.FloorToInt((float)y / dh * readable.height), 0, readable.height - 1);
            for (int x = 0; x < dw; x++)
            {
                int sx = Mathf.Clamp(Mathf.FloorToInt((float)x / dw * readable.width), 0, readable.width - 1);
                Color c = readable.GetPixel(sx, sy);
                BlendPx(dst, dx + x, dy + y, c);
            }
        }

        if (createdTemp) Object.Destroy(readable);
    }

    private static void ClearTex(Texture2D tex)
    {
        Color[] clear = new Color[tex.width * tex.height];
        tex.SetPixels(clear);
    }

    private static void SetPx(Texture2D tex, int x, int y, Color col)
    {
        if (x < 0 || x >= tex.width || y < 0 || y >= tex.height) return;
        tex.SetPixel(x, y, col);
    }

    private static void BlendPx(Texture2D tex, int x, int y, Color col)
    {
        if (x < 0 || x >= tex.width || y < 0 || y >= tex.height) return;
        Color bg = tex.GetPixel(x, y);
        tex.SetPixel(x, y, Color.Lerp(bg, col, col.a));
    }

    private static void FillRect(Texture2D tex, int rx, int ry, int rw, int rh, Color col)
    {
        for (int y = ry; y < ry + rh; y++)
            for (int x = rx; x < rx + rw; x++)
                SetPx(tex, x, y, col);
    }

    private static void DrawRectOutline(Texture2D tex, int rx, int ry, int rw, int rh, int thickness, Color col)
    {
        FillRect(tex, rx, ry, rw, thickness, col);
        FillRect(tex, rx, ry + rh - thickness, rw, thickness, col);
        FillRect(tex, rx, ry, thickness, rh, col);
        FillRect(tex, rx + rw - thickness, ry, thickness, rh, col);
    }

    private static void FillCircle(Texture2D tex, int cx, int cy, int r, Color col)
    {
        int r2 = r * r;
        for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
                if (x * x + y * y <= r2)
                    SetPx(tex, cx + x, cy + y, col);
    }

    private static void DrawCircleOutline(Texture2D tex, int cx, int cy, int r, int thickness, Color col)
    {
        int outer = r * r;
        int inner = Mathf.Max(0, r - thickness) * Mathf.Max(0, r - thickness);
        for (int y = -r; y <= r; y++)
            for (int x = -r; x <= r; x++)
            {
                int d2 = x * x + y * y;
                if (d2 <= outer && d2 >= inner)
                    BlendPx(tex, cx + x, cy + y, col);
            }
    }

    private static void DrawArc(Texture2D tex, int cx, int cy, int r, float degMin, float degMax, int thickness, Color col)
    {
        int steps = Mathf.Max(24, r * 4);
        for (int i = 0; i <= steps; i++)
        {
            float rad = Mathf.Lerp(degMin, degMax, (float)i / steps) * Mathf.Deg2Rad;
            int px = cx + Mathf.RoundToInt(Mathf.Cos(rad) * r);
            int py = cy + Mathf.RoundToInt(Mathf.Sin(rad) * r);
            FillCircle(tex, px, py, Mathf.Max(1, thickness / 2), col);
        }
    }

    private static void DrawLine(Texture2D tex, int x0, int y0, int x1, int y1, int thickness, Color col)
    {
        int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 2;
        if (steps <= 0)
        {
            FillCircle(tex, x0, y0, Mathf.Max(1, thickness / 2), col);
            return;
        }
        int r = Mathf.Max(1, thickness / 2);
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            int px = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
            int py = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
            FillCircle(tex, px, py, r, col);
        }
    }
}
