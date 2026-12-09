using System.Globalization;
using System.Numerics;
using HexMolecularSynthesis.Core;
using Raylib_cs;

namespace HexMolecularSynthesis.Demo;

internal static class RenderHelpers
{
    public static Color ParseHex(string? hex, byte alpha = 255)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return new Color((byte)200, (byte)200, (byte)200, alpha);
        }

        string clean = hex.Trim().TrimStart('#');
        if (clean.Length == 6 &&
            byte.TryParse(clean.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
            byte.TryParse(clean.AsSpan(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
            byte.TryParse(clean.AsSpan(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
        {
            return new Color(r, g, b, alpha);
        }

        return new Color((byte)200, (byte)200, (byte)200, alpha);
    }

    public static Color ScaleBrightness(Color c, float factor, byte? overrideAlpha = null)
    {
        static byte ClampByte(float v) => (byte)Math.Clamp((int)v, 0, 255);
        return new Color(
            ClampByte(c.R * factor),
            ClampByte(c.G * factor),
            ClampByte(c.B * factor),
            overrideAlpha ?? c.A);
    }

    public static void DrawDashedLine(Vector2 start, Vector2 end, float dashLen, float gapLen, float thickness, Color color)
    {
        Vector2 delta = end - start;
        float total = delta.Length();
        if (total <= 0.001f) return;

        Vector2 dir = delta / total;
        float dist = 0f;
        while (dist < total)
        {
            float segEnd = MathF.Min(total, dist + dashLen);
            Raylib.DrawLineEx(start + dir * dist, start + dir * segEnd, thickness, color);
            dist += dashLen + gapLen;
        }
    }

    private static Vector2 PointyHexVertex(Vector2 center, float size, int index)
    {
        float rad = (index * 60f - 30f) * (MathF.PI / 180f);
        return new Vector2(center.X + size * MathF.Cos(rad), center.Y + size * MathF.Sin(rad));
    }

    public static void DrawPointyHexFill(Vector2 center, float size, Color color)
    {
        Raylib.DrawPoly(center, 6, size, 30f, color);
    }

    public static void DrawPointyHexOutline(Vector2 center, float size, float thickness, Color color)
    {
        for (int i = 0; i < 6; i++)
        {
            Vector2 v0 = PointyHexVertex(center, size, i);
            Vector2 v1 = PointyHexVertex(center, size, (i + 1) % 6);
            Raylib.DrawLineEx(v0, v1, thickness, color);
        }
    }

    public static Color GetElementColor(RecipeCatalog catalog, string symbol)
    {
        if (catalog.Elements.TryGetValue(symbol, out var entry))
        {
            return ParseHex(entry.ColorHex);
        }
        return new Color((byte)140, (byte)165, (byte)195, (byte)255);
    }

    public static void DrawMolecularBondDiagram(
        RecipeCatalog catalog,
        SynthesisRecipeDef recipe,
        Vector2 boxCenter,
        float hexSize)
    {
        if (recipe.Pattern.Count == 0) return;

        const float sqrt3 = 1.7320508f;
        var pts = new Vector2[recipe.Pattern.Count];
        Vector2 minP = new(float.MaxValue, float.MaxValue);
        Vector2 maxP = new(float.MinValue, float.MinValue);

        for (int i = 0; i < recipe.Pattern.Count; i++)
        {
            var a = recipe.Pattern[i];
            float px = hexSize * sqrt3 * (a.Q + a.R * 0.5f);
            float py = hexSize * 1.5f * a.R;
            pts[i] = new Vector2(px, py);
            if (px < minP.X) minP.X = px;
            if (py < minP.Y) minP.Y = py;
            if (px > maxP.X) maxP.X = px;
            if (py > maxP.Y) maxP.Y = py;
        }

        Vector2 mid = (minP + maxP) * 0.5f;
        for (int i = 0; i < pts.Length; i++)
        {
            pts[i] = boxCenter + (pts[i] - mid);
        }

        foreach (int[] bond in recipe.Bonds)
        {
            if (bond.Length >= 2 &&
                bond[0] >= 0 && bond[0] < pts.Length &&
                bond[1] >= 0 && bond[1] < pts.Length)
            {
                Raylib.DrawLineEx(pts[bond[0]], pts[bond[1]], 4.0f, new Color((byte)145, (byte)225, (byte)255, (byte)150));
            }
        }

        int codeSize = hexSize >= 18f ? 12 : 10;
        for (int i = 0; i < recipe.Pattern.Count; i++)
        {
            string elem = recipe.Pattern[i].Element;
            Color col = GetElementColor(catalog, elem);
            DrawPointyHexFill(pts[i], hexSize - 1.5f, new Color(col.R, col.G, col.B, (byte)225));
            DrawPointyHexOutline(pts[i], hexSize - 1.5f, 1.5f, ScaleBrightness(col, 1.3f, 240));
            int tw = Raylib.MeasureText(elem, codeSize);
            DrawTextShadowed(elem, (int)(pts[i].X - tw * 0.5f), (int)(pts[i].Y - codeSize * 0.5f), codeSize, Color.White);
        }
    }

    public static int MeasureText(string text, int fontSize) =>
        Raylib.MeasureText(text, fontSize);

    public static void DrawTextShadowed(string text, int x, int y, int fontSize, Color color)
    {
        if (string.IsNullOrEmpty(text)) return;
        Raylib.DrawText(text, x + 1, y + 1, fontSize, new Color((byte)6, (byte)8, (byte)14, (byte)220));
        Raylib.DrawText(text, x, y, fontSize, color);
    }

    public static bool DrawButton(
        Rectangle rect,
        string label,
        bool enabled,
        bool active,
        Vector2 mousePos,
        bool clicked,
        int fontSize = 14)
    {
        bool hovered = enabled && Raylib.CheckCollisionPointRec(mousePos, rect);
        Color bg = !enabled
            ? new Color((byte)28, (byte)32, (byte)42, (byte)200)
            : active
                ? new Color((byte)34, (byte)86, (byte)118, (byte)245)
                : hovered
                    ? new Color((byte)44, (byte)64, (byte)88, (byte)245)
                    : new Color((byte)30, (byte)40, (byte)56, (byte)230);
        Color border = !enabled
            ? new Color((byte)56, (byte)64, (byte)78, (byte)200)
            : active
                ? new Color((byte)96, (byte)214, (byte)255, (byte)255)
                : hovered
                    ? new Color((byte)130, (byte)190, (byte)235, (byte)255)
                    : new Color((byte)74, (byte)98, (byte)128, (byte)220);
        Color fg = enabled ? Color.White : new Color((byte)110, (byte)120, (byte)136, (byte)220);

        Raylib.DrawRectangleRec(rect, bg);
        Raylib.DrawRectangleLinesEx(rect, active ? 1.8f : 1.2f, border);

        int tw = Raylib.MeasureText(label, fontSize);
        int tx = (int)(rect.X + (rect.Width - tw) * 0.5f);
        int ty = (int)(rect.Y + (rect.Height - fontSize) * 0.5f);
        DrawTextShadowed(label, tx, ty, fontSize, fg);

        return enabled && hovered && clicked;
    }
}
