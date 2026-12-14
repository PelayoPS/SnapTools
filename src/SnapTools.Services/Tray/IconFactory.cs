using SnapTools.Interop;

namespace SnapTools.Services.Tray;

/// <summary>
/// Dibuja el icono de la app por código (cuadrado redondeado azul con un visor blanco),
/// con suavizado por supermuestreo 4×4. Se sustituirá por el icono definitivo en la fase 5.
/// </summary>
public static unsafe class IconFactory
{
    public static nint CreateAppIcon(int size = 32)
    {
        const int ss = 4;
        float s = size / 32f;
        var pixels = new uint[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int bg = 0, fg = 0;
                for (int sy = 0; sy < ss; sy++)
                {
                    for (int sx = 0; sx < ss; sx++)
                    {
                        float px = (x + (sx + 0.5f) / ss) / s, py = (y + (sy + 0.5f) / ss) / s; // en unidades de 32 px
                        if (InRoundedRect(px, py, 1, 1, 31, 31, 7)) bg++;
                        if (InViewfinder(px, py)) fg++;
                    }
                }
                float a = bg / (float)(ss * ss), f = fg / (float)(ss * ss);
                // Mezcla del blanco sobre el azul #0078D4; los iconos usan alfa sin premultiplicar.
                float r = 0x00 * (1 - f) + 255 * f, g = 0x78 * (1 - f) + 255 * f, b = 0xD4 * (1 - f) + 255 * f;
                pixels[y * size + x] = ((uint)(a * 255) << 24) | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
            }
        }

        var color = DibBitmap.Create(size, size);
        pixels.AsSpan().CopyTo(color.Pixels);
        var mask = Gdi32.CreateBitmap(size, size, 1, 1, null);
        var info = new ICONINFO { fIcon = 1, hbmColor = color.HBitmap, hbmMask = mask };
        var icon = User32.CreateIconIndirect(&info);
        color.Dispose();
        Gdi32.DeleteObject(mask);
        return icon;
    }

    private static bool InRoundedRect(float x, float y, float l, float t, float r, float b, float radius)
    {
        if (x < l || x > r || y < t || y > b) return false;
        float cx = Math.Clamp(x, l + radius, r - radius), cy = Math.Clamp(y, t + radius, b - radius);
        float dx = x - cx, dy = y - cy;
        return dx * dx + dy * dy <= radius * radius;
    }

    /// <summary>Cuatro esquinas de visor y un punto central.</summary>
    private static bool InViewfinder(float x, float y)
    {
        const float inset = 8, len = 6, th = 2.2f, max = 32 - inset;
        bool cornerH(float cx, float cy, float dir) => y >= cy && y <= cy + th && (dir > 0 ? x >= cx && x <= cx + len : x <= cx && x >= cx - len);
        bool cornerV(float cx, float cy, float dir) => x >= cx && x <= cx + th && (dir > 0 ? y >= cy && y <= cy + len : y <= cy && y >= cy - len);

        if (cornerH(inset, inset, 1) || cornerV(inset, inset, 1)) return true;
        if (cornerH(max, inset, -1) || cornerV(max - th, inset, 1)) return true;
        if (cornerH(inset, max - th, 1) || cornerV(inset, max, -1)) return true;
        if (cornerH(max, max - th, -1) || cornerV(max - th, max, -1)) return true;
        float dx = x - 16, dy = y - 16;
        return dx * dx + dy * dy <= 3.2f * 3.2f;
    }
}
