using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI.Xaml;
using SnapTools.Core.Imaging;
using SnapTools.Effects;
using Windows.Foundation;

namespace SnapTools.Editor;

/// <summary>
/// Ventana mínima del spike (T0.7): mide cuánto tarda WinUI 3 + Win2D en mostrar una captura.
/// Se sustituye por el editor real en la fase 2.
/// </summary>
public sealed class SpikeCanvasWindow : Window
{
    private readonly PixelBuffer _image;
    private CanvasBitmap? _bitmap;
    private bool _drawn;

    public event Action? FirstDraw;

    public SpikeCanvasWindow(PixelBuffer image)
    {
        _image = image;
        Title = "SnapTools · spike Win2D";
        var canvas = new CanvasControl();
        canvas.CreateResources += (s, _) => _bitmap = RenderDevice.ToCanvasBitmap(s, _image);
        canvas.Draw += OnDraw;
        Content = canvas;
        Closed += (_, _) =>
        {
            canvas.RemoveFromVisualTree();
            _bitmap?.Dispose();
        };
    }

    private void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (_bitmap is null) return;
        double scale = Math.Min(1.0, Math.Min(sender.ActualWidth / _image.Width, sender.ActualHeight / _image.Height));
        var dest = new Rect(0, 0, _image.Width * scale, _image.Height * scale);
        args.DrawingSession.DrawImage(_bitmap, dest, new Rect(0, 0, _image.Width, _image.Height));
        if (!_drawn)
        {
            _drawn = true;
            FirstDraw?.Invoke();
        }
    }
}
