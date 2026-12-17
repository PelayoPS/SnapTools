using System.Runtime.InteropServices.WindowsRuntime;
using SnapTools.Core.Imaging;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace SnapTools.Services.Ocr;

/// <summary>
/// Reconocimiento de texto con el motor de Windows (QOL-08), sin red ni dependencias. Usa los
/// idiomas del perfil del usuario; si ninguno tiene OCR instalado, <see cref="IsAvailable"/> es false.
/// </summary>
public static class OcrService
{
    public static bool IsAvailable => OcrEngine.TryCreateFromUserProfileLanguages() is not null;

    /// <summary>Texto reconocido (una línea por línea detectada) o null si no hay motor de OCR.</summary>
    public static async Task<string?> RecognizeAsync(PixelBuffer image)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null) return null;

        // El motor tiene un tamaño máximo (OcrEngine.MaxImageDimension); las imágenes pequeñas se
        // amplían para que el texto de UI (≈12 px) se reconozca mejor.
        var input = image;
        int max = (int)OcrEngine.MaxImageDimension;
        double scale = Math.Min(image.Height < 300 ? 2.0 : 1.0, Math.Min((double)max / image.Width, (double)max / image.Height));
        if (Math.Abs(scale - 1) > 0.01)
        {
            input = ImageOps.Resize(image, Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
        }

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(input.Data.AsBuffer(), BitmapPixelFormat.Bgra8,
            input.Width, input.Height, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        return string.Join(Environment.NewLine, result.Lines.Select(l => l.Text)).Trim();
    }
}
