using System;

namespace V81TestChn;

internal static class NativeKeyDrawingCheck
{
    // A conservative test: padded glyph UVs must enclose the glyph's atlas center.
    // A match is evidence about this coordinate only, not proof of correct appearance.
    internal static bool ContainsGlyphCenter(float minX, float minY, float maxX, float maxY,
        int x, int y, int width, int height, int atlasWidth, int atlasHeight)
    {
        if (atlasWidth <= 0 || atlasHeight <= 0 || width <= 0 || height <= 0 ||
            float.IsNaN(minX) || float.IsNaN(minY) || float.IsNaN(maxX) || float.IsNaN(maxY) ||
            float.IsInfinity(minX) || float.IsInfinity(minY) || float.IsInfinity(maxX) || float.IsInfinity(maxY)) return false;
        var centerX = (x + width * 0.5f) / atlasWidth;
        var centerY = (y + height * 0.5f) / atlasHeight;
        return centerX >= minX - 0.00001f && centerX <= maxX + 0.00001f &&
            centerY >= minY - 0.00001f && centerY <= maxY + 0.00001f;
    }
}
