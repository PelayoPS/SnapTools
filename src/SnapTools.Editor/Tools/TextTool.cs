using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SnapTools.Core.Document;
using SnapTools.Core.Settings;
using SnapTools.Effects;
using Windows.System;

namespace SnapTools.Editor.Tools;

/// <summary>
/// Texto con edición en el sitio: un <see cref="TextBox"/> sin bordes sobre el
/// lienzo, con la fuente escalada al zoom. Al confirmar se mide con el motor de texto real (el
/// mismo que pinta) y se crea o actualiza el <see cref="TextObject"/>.
/// Confirmar: clic fuera, Esc o Ctrl+Enter. Un texto vacío se elimina.
/// </summary>
internal sealed class TextTool(EditorCanvas canvas) : EditorTool(canvas, ToolKind.Text)
{
    private TextBox? _box;
    private TextObject? _editing;
    private Vector2 _position;
    private TextStyle _style = null!;
    private Vector2 _measured;

    public override InputSystemCursorShape Cursor => InputSystemCursorShape.IBeam;

    public bool IsEditing => _box is not null;

    /// <summary>Se está editando un texto que ya estaba en el documento.</summary>
    public bool IsEditingExisting => _editing is not null;

    public override void Deactivate() => CommitEdit();

    public override void OnPressed(Vector2 p, Modifiers mods)
    {
        if (IsEditing)
        {
            CommitEdit(); // clic fuera del cuadro: confirmar
            return;
        }
        if (State.HitTest(p, Canvas.Tolerance()) is TextObject existing) BeginEdit(existing.Position, existing);
        else BeginEdit(p, null);
    }

    public void BeginEdit(Vector2 position, TextObject? existing)
    {
        CommitEdit();
        _editing = existing;
        _position = position;
        _style = existing?.Style ?? StyleFactory.Text(Style);
        if (existing is not null)
        {
            Canvas.Hidden.Add(existing.Id);
            Canvas.Select(existing.Id);
        }
        else
        {
            Canvas.ClearSelection();
        }

        _box = new TextBox
        {
            Text = existing?.Text ?? "",
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            MinWidth = 8,
            MinHeight = 0,
            IsSpellCheckEnabled = false,
        };
        MakeTransparent(_box);
        ApplyStyleToBox();
        _box.TextChanged += (_, _) => Remeasure();
        _box.KeyDown += (_, e) =>
        {
            bool ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (e.Key == VirtualKey.Escape || (e.Key == VirtualKey.Enter && ctrl))
            {
                e.Handled = true;
                CommitEdit();
                Canvas.FocusCanvas();
            }
        };
        _box.LostFocus += (_, _) => CommitEdit();
        _box.Loaded += (_, _) =>
        {
            _box?.Focus(FocusState.Programmatic);
            _box?.SelectAll();
        };
        Canvas.Overlay.Children.Add(_box);
        Remeasure();
        Canvas.Invalidate();
    }

    /// <summary>Cambio de estilo desde la barra de propiedades mientras se escribe.</summary>
    public override void OnStyleChanged(Action<ToolStyleSettings> change)
    {
        if (_box is null) return;
        _style = StyleFactory.Restyle(_style, change);
        ApplyStyleToBox();
        Remeasure();
    }

    public void CommitEdit()
    {
        if (_box is not { } box) return;
        _box = null; // evita la reentrada por LostFocus
        var text = box.Text.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd('\n');
        Canvas.Overlay.Children.Remove(box);
        var editing = _editing;
        _editing = null;
        if (editing is not null) Canvas.Hidden.Remove(editing.Id);

        if (string.IsNullOrWhiteSpace(text))
        {
            if (editing is not null) Canvas.Commit(State.Remove([editing.Id]), "Eliminar texto");
            Canvas.Invalidate();
            return;
        }

        var size = AnnotationRenderer.MeasureText(Canvas.Device, text, _style);
        if (editing is not null)
        {
            var updated = editing with { Text = text, Style = _style, Size = size };
            if (updated != editing) Canvas.Commit(State.Replace(updated), "Editar texto");
            Canvas.Select(editing.Id);
        }
        else
        {
            var created = new TextObject(Document.NewId(), _position, text, _style, size);
            Canvas.Commit(State.Add(created), "Texto");
            Canvas.Select(created.Id);
        }
        Canvas.Invalidate();
    }

    public override void OnViewChanged()
    {
        if (_box is not null) ApplyStyleToBox();
    }

    public override void CommitPending() => CommitEdit();

    private void ApplyStyleToBox()
    {
        if (_box is null) return;
        var color = new SolidColorBrush(AnnotationRenderer.ToColor(_style.Color));
        _box.FontFamily = new FontFamily(_style.FontFamily);
        _box.FontSize = Math.Max(1, _style.FontSize * Canvas.View.Scale);
        _box.FontWeight = _style.Bold ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal;
        _box.Foreground = color;
        foreach (var key in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused" })
        {
            _box.Resources[key] = color;
        }
        var screen = Canvas.View.ToScreen(_position);
        Microsoft.UI.Xaml.Controls.Canvas.SetLeft(_box, screen.X);
        Microsoft.UI.Xaml.Controls.Canvas.SetTop(_box, screen.Y);
    }

    private static void MakeTransparent(TextBox box)
    {
        var transparent = new SolidColorBrush(Colors.Transparent);
        box.Background = transparent;
        foreach (var key in new[]
        {
            "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
            "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused",
        })
        {
            box.Resources[key] = transparent;
        }
    }

    private void Remeasure()
    {
        if (_box is null) return;
        _measured = AnnotationRenderer.MeasureText(Canvas.Device, _box.Text, _style);
        Canvas.Invalidate();
    }

    /// <summary>Mientras se escribe: fondo del texto (si lo tiene) y marco discontinuo de la zona editable.</summary>
    public override void DrawDocument(CanvasDrawingSession ds)
    {
        if (_box is null || _style.Background is not { } bg) return;
        float pad = MathF.Round(_style.FontSize * 0.25f);
        ds.FillRoundedRectangle(new Windows.Foundation.Rect(_position.X - pad, _position.Y - pad, _measured.X + 2 * pad, _measured.Y + 2 * pad),
            pad, pad, AnnotationRenderer.ToColor(bg));
    }

    public override void DrawScreen(CanvasDrawingSession ds)
    {
        if (_box is null) return;
        using var dashed = new CanvasStrokeStyle { DashStyle = CanvasDashStyle.Dash };
        var frame = new RectF(_position.X, _position.Y, MathF.Max(_measured.X, 4), _measured.Y).Inflate(Canvas.View.ToDocumentLength(4));
        Canvas.DrawScreenRect(ds, frame, EditorCanvas.Accent, 1, dashed);
    }
}
