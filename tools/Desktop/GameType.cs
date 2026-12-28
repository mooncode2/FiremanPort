using UnityEngine;

public sealed partial class FiremanDesktop
{
    // Fireman's NGUI shader selects one of four packed glyph channels using
    // the vertex colour. Keep the native outline and original atlas metrics.
    static void DrawGlyph(UIFont font, BMGlyph g, Rect rect, Color tint)
    {
        var uv = new Rect((float)g.x / font.texWidth, 1f - (float)(g.y + g.height) / font.texHeight,
            (float)g.width / font.texWidth, (float)g.height / font.texHeight);
        Color color = tint * .49f;
        if (g.channel == 1) color.b += .51f;
        else if (g.channel == 2) color.g += .51f;
        else if (g.channel == 4) color.r += .51f;
        else if (g.channel == 8) color.a += .51f;
        else color = tint;
        Graphics.DrawTexture(rect, font.texture, uv, 0, 0, 0, 0, color, font.material);
    }

    static bool GameTitle(float x, float y, float w, float h, string value, float size, Color tint)
    {
        if (string.IsNullOrEmpty(value) || originals == null) return false;
        var font = DesktopText.English ? originals[1] : russian;
        if (value == "Русский") font = russian;
        if (value == "English") font = originals[1];
        if (font == null || font.texture == null || !font.bmFont.isValid) return false;
        float pixels = 0;
        foreach (char c in value)
        {
            var g = font.bmFont.GetGlyph(c == 'ё' ? 'е' : c);
            if (g == null || (c == 'ё' && font.bmFont.GetGlyph('.') == null)) return false;
            pixels += g.advance;
        }
        float scale = Mathf.Min(size * (font == russian ? 1.2f : 1.4f) / font.size, (w - 12) / Mathf.Max(pixels, 1));
        float pen = x + (w - pixels * scale) / 2;
        float top = y + (h - font.size * scale) / 2;
        foreach (char c in value)
        {
            var g = font.bmFont.GetGlyph(c == 'ё' ? 'е' : c);
            if (c != ' ')
            {
                var rect = new Rect(pen + g.offsetX * scale, top + g.offsetY * scale, g.width * scale, g.height * scale);
                DrawGlyph(font, g, rect, tint);
                // The Russian atlas has no ё. Use its own е and two dots.
                if (c == 'ё')
                {
                    float dot = scale * 13;
                    for (int side = -1; side <= 1; side += 2)
                        DrawGlyph(font, font.bmFont.GetGlyph('.'), new Rect(rect.center.x + (side * .52f - .5f) * dot,
                            rect.y - .76f * dot, dot, dot), tint);
                }
            }
            pen += g.advance * scale;
        }
        return true;
    }
}
