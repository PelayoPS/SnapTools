using System.Numerics;

namespace SnapTools.Core.Document;

/// <summary>
/// Zoom y desplazamiento del lienzo (UI-05). <see cref="Zoom"/> son píxeles físicos de pantalla por
/// píxel de imagen: 100 % muestra la captura nítida, aunque Windows esté escalado al 150 %.
/// <see cref="Pan"/> y <see cref="Size"/> van en DIPs (unidades de XAML).
/// </summary>
public sealed class Viewport
{
    public static readonly float[] ZoomLevels =
        [0.05f, 0.1f, 0.125f, 0.25f, 1 / 3f, 0.5f, 2 / 3f, 0.75f, 1, 1.25f, 1.5f, 2, 3, 4, 6, 8, 12, 16, 24, 32];

    public const float MinZoom = 0.05f;
    public const float MaxZoom = 32;

    public float Zoom { get; private set; } = 1;

    /// <summary>Posición en pantalla (DIPs) del origen de la imagen.</summary>
    public Vector2 Pan { get; private set; }

    /// <summary>Píxeles físicos por DIP (escala de Windows: 1, 1,25, 1,5…).</summary>
    public float DpiScale { get; set; } = 1;

    /// <summary>Tamaño del lienzo en DIPs.</summary>
    public Vector2 Size { get; set; }

    /// <summary>Si es true, la imagen se reajusta al cambiar el tamaño de la ventana.</summary>
    public bool FitMode { get; private set; }

    /// <summary>DIPs por píxel de imagen.</summary>
    public float Scale => Zoom / DpiScale;

    public Matrix3x2 Matrix => Matrix3x2.CreateScale(Scale) * Matrix3x2.CreateTranslation(Pan);

    public Vector2 ToScreen(Vector2 doc) => doc * Scale + Pan;

    public Vector2 ToDocument(Vector2 screen) => (screen - Pan) / Scale;

    /// <summary>Convierte una distancia en DIPs a píxeles de imagen (tolerancias, tiradores).</summary>
    public float ToDocumentLength(float dips) => dips / Scale;

    public void ZoomAt(float zoom, Vector2 anchor)
    {
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        var doc = ToDocument(anchor);
        Zoom = zoom;
        Pan = anchor - doc * Scale;
        FitMode = false;
        SnapPan();
    }

    /// <summary>Siguiente nivel de zoom (Ctrl+rueda, Ctrl++ / Ctrl+-).</summary>
    public void ZoomStep(int direction, Vector2 anchor)
    {
        float next = Zoom;
        if (direction > 0)
        {
            foreach (var z in ZoomLevels) if (z > Zoom * 1.001f) { next = z; break; }
        }
        else
        {
            for (int i = ZoomLevels.Length - 1; i >= 0; i--) if (ZoomLevels[i] < Zoom * 0.999f) { next = ZoomLevels[i]; break; }
        }
        ZoomAt(next, anchor);
    }

    /// <summary>Ajusta el contenido a la ventana sin ampliar por encima del 100 %.</summary>
    public void Fit(RectF content, float marginDips = 24)
    {
        if (content.IsEmpty || Size.X <= 0 || Size.Y <= 0) return;
        var available = Vector2.Max(Size - new Vector2(2 * marginDips), new Vector2(1));
        float fit = MathF.Min(available.X / content.Width, available.Y / content.Height) * DpiScale;
        Zoom = Math.Clamp(MathF.Min(1, fit), MinZoom, MaxZoom);
        Center(content);
        FitMode = true;
    }

    /// <summary>Zoom al 100 % centrado en el contenido.</summary>
    public void ActualSize(RectF content)
    {
        Zoom = 1;
        Center(content);
        FitMode = false;
    }

    public void Center(RectF content)
    {
        Pan = Size / 2 - content.Center * Scale;
        SnapPan();
    }

    public void PanBy(Vector2 delta)
    {
        Pan += delta;
        FitMode = false;
    }

    /// <summary>Alinea el origen a píxeles físicos: al 100 % cada píxel de imagen cae en uno de pantalla.</summary>
    public void SnapPan() => Pan = new Vector2(MathF.Round(Pan.X * DpiScale), MathF.Round(Pan.Y * DpiScale)) / DpiScale;
}
