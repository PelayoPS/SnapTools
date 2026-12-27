using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Editor.Tools;
using SnapTools.Effects;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace SnapTools.Editor;

internal enum Handle { None, TopLeft, Top, TopRight, Right, BottomRight, Bottom, BottomLeft, Left, Start, End }

internal readonly record struct Modifiers(bool Shift, bool Ctrl, bool Alt)
{
    public static Modifiers From(VirtualKeyModifiers m) =>
        new(m.HasFlag(VirtualKeyModifiers.Shift), m.HasFlag(VirtualKeyModifiers.Control), m.HasFlag(VirtualKeyModifiers.Menu));
}

/// <summary>
/// Lienzo del editor: Win2D (<see cref="CanvasControl"/>) + una capa XAML encima para editar texto
/// en el sitio. Gestiona zoom/desplazamiento, selección y delega el ratón en la
/// herramienta activa.
/// </summary>
internal sealed partial class EditorCanvas : Grid
{
    public static readonly Color Accent = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);

    /// <summary>Marcos de selección. No depende del dispositivo: uno para todos los fotogramas.</summary>
    public static readonly CanvasStrokeStyle Dashed = new() { DashStyle = CanvasDashStyle.Dash };

    private const float HandleSizeDips = 8;

    private readonly CanvasControl _canvas;
    private readonly Dictionary<ToolKind, EditorTool> _tools = [];
    private readonly HashSet<int> _selection = [];
    private readonly Dictionary<InputSystemCursorShape, InputSystemCursor> _cursors = [];
    private CanvasBitmap? _base;
    private PixelBuffer? _baseSource;
    private RedactionCompositor? _compositor;
    private EditorTool _tool;
    private ToolKind _previousTool = ToolKind.Select;
    private bool _spaceDown, _panning, _toolDown, _firstLayout = true, _firstDraw;
    private Vector2 _panLast;

    public EditorCanvas(EditorDocument document, Func<ToolKind, ToolStyleSettings> styleFor)
    {
        Document = document;
        StyleFor = styleFor;
        Background = new SolidColorBrush(Colors.Transparent);

        // El recuadro de foco solo aparece al llegar con el teclado; hacia dentro, para que no lo tape el borde.
        _canvas = new CanvasControl { ClearColor = Colors.Transparent, IsTabStop = true, UseSystemFocusVisuals = true, FocusVisualMargin = new Thickness(3) };
        AutomationProperties.SetHelpText(_canvas, Strings.CanvasHelp);
        UpdateName();
        _canvas.CreateResources += OnCreateResources;
        _canvas.Draw += OnDraw;
        Overlay = new Canvas { IsHitTestVisible = true };
        Children.Add(_canvas);
        Children.Add(Overlay);

        _tools[ToolKind.Select] = new SelectTool(this);
        foreach (var k in new[] { ToolKind.Pen, ToolKind.Highlighter }) _tools[k] = new PenTool(this, k);
        foreach (var k in new[] { ToolKind.Arrow, ToolKind.Line, ToolKind.Rectangle, ToolKind.Ellipse, ToolKind.Redact, ToolKind.Spotlight }) _tools[k] = new ShapeTool(this, k);
        _tools[ToolKind.Counter] = new CounterTool(this);
        _tools[ToolKind.Text] = new TextTool(this);
        _tools[ToolKind.Eraser] = new EraserTool(this);
        _tools[ToolKind.Crop] = new CropTool(this);
        _tools[ToolKind.Eyedropper] = new EyedropperTool(this);
        _tool = _tools[ToolKind.Select];

        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerCaptureLost += (_, _) => EndPointer();
        PointerWheelChanged += OnPointerWheelChanged;
        PointerExited += (_, _) =>
        {
            CursorMoved?.Invoke(null);
            if (!_toolDown) _tool.OnPointerExited();
        };
        DoubleTapped += (_, e) => _tool.OnDoubleClick(View.ToDocument(ToVector(e.GetPosition(this))));
        SizeChanged += (_, _) => OnLayoutChanged();
        Loaded += (_, _) =>
        {
            XamlRoot.Changed += (_, _) => OnLayoutChanged();
            OnLayoutChanged();
        };
        Unloaded += (_, _) =>
        {
            _canvas.RemoveFromVisualTree();
            _compositor?.Dispose();
            _base?.Dispose();
        };

        Document.History.Changed += () =>
        {
            bool deselected = _selection.RemoveWhere(id => Document.State.Find(id) is null) > 0;
            if (!ReferenceEquals(_baseSource, Document.BaseImage))
            {
                // Rotar o redimensionar cambia la imagen base (también al deshacer): se vuelve a encajar.
                _ = BaseBitmap;
                ZoomFit();
            }
            else RefitIfNeeded(); // un recorte o un borde, también al deshacerlos
            UpdateName();
            Invalidate();
            DocumentChanged?.Invoke();
            if (deselected) SelectionChanged?.Invoke();
        };
    }

    /// <summary>Nombre del lienzo para el lector de pantalla: el tamaño de lo que se exporta.</summary>
    private void UpdateName() => _canvas.Named(Strings.CanvasName(Document.OutputBounds.Width, Document.OutputBounds.Height));

    public EditorDocument Document { get; }

    public Viewport View { get; } = new();

    public Func<ToolKind, ToolStyleSettings> StyleFor { get; }

    /// <summary>Capa XAML sobre el lienzo (cuadro de edición de texto).</summary>
    public Canvas Overlay { get; }

    public ICanvasResourceCreator Device => _canvas;

    /// <summary>Imagen base en la GPU; se regenera si el documento ha cambiado de imagen.</summary>
    public CanvasBitmap? BaseBitmap
    {
        get
        {
            if (_base is not null && !ReferenceEquals(_baseSource, Document.BaseImage))
            {
                _base.Dispose();
                _base = RenderDevice.ToCanvasBitmap(_canvas, Document.BaseImage);
                _baseSource = Document.BaseImage;
            }
            return _base;
        }
    }

    public ToolKind CurrentTool => _tool.Kind;

    public EditorTool Tool => _tool;

    /// <summary>Objetos que no se pintan (el texto que se está editando).</summary>
    public HashSet<int> Hidden { get; } = [];

    public event Action? ToolChanged;
    public event Action? SelectionChanged;
    public event Action? DocumentChanged;
    public event Action? ViewChanged;
    public event Action<Vector2?>? CursorMoved;
    public event Action<ArgbColor>? ColorPicked;
    public event Action? FirstDraw;

    // ---------------------------------------------------------------- Herramientas

    public void SetTool(ToolKind kind)
    {
        if (kind == _tool.Kind) return;
        _tool.Deactivate();
        if (_tool.Kind is not (ToolKind.Eyedropper or ToolKind.Crop)) _previousTool = _tool.Kind;
        _tool = _tools[kind];
        if (kind is not (ToolKind.Select or ToolKind.Eyedropper)) ClearSelection();
        _tool.Activate();
        RefitIfNeeded();
        Invalidate();
        ToolChanged?.Invoke();
    }

    /// <summary>Vuelve a la herramienta anterior (tras el cuentagotas o el recorte).</summary>
    public void RestorePreviousTool() => SetTool(_previousTool);

    public T GetTool<T>(ToolKind kind) where T : EditorTool => (T)_tools[kind];

    internal void RaiseColorPicked(ArgbColor color) => ColorPicked?.Invoke(color);

    public void Commit(DocumentState next, string? mergeKey = null) => Document.History.Apply(next, mergeKey);

    /// <summary>Termina lo que esté a medias (texto en edición) antes de copiar, guardar o cerrar.</summary>
    public void FinishPendingEdit() => _tool.CommitPending();

    /// <summary>
    /// Se ha creado la imagen final: cuando se termine de usar sobra mucha memoria, que ni .NET ni la GPU
    /// devuelven por su cuenta.
    /// </summary>
    public event Action? OutputRendered;

    /// <summary>Devuelve al sistema la memoria que ya no se usa. No toca la imagen ni las capas en pantalla.</summary>
    public void TrimMemory()
    {
        GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        _canvas.Device?.Trim();
    }

    /// <summary>Imagen final (lo que se copia, guarda, arrastra o fija), tras confirmar la edición pendiente.</summary>
    public PixelBuffer RenderOutput()
    {
        FinishPendingEdit();
        var image = DocumentRenderer.Render(Document, Device, BaseBitmap, _compositor);
        OutputRendered?.Invoke();
        return image;
    }

    /// <summary>Edita un texto existente (doble clic con la herramienta de selección).</summary>
    public void EditText(TextObject text)
    {
        SetTool(ToolKind.Text);
        GetTool<TextTool>(ToolKind.Text).BeginEdit(text.Position, text);
    }

    // ---------------------------------------------------------------- Selección

    public IReadOnlyCollection<int> Selection => _selection;

    public List<Annotation> SelectedObjects() => Document.State.Objects.Where(o => _selection.Contains(o.Id)).ToList();

    public void Select(int id) => SelectMany([id], add: false);

    public void SelectMany(IEnumerable<int> ids, bool add)
    {
        if (!add) _selection.Clear();
        foreach (var id in ids) _selection.Add(id);
        OnSelectionChanged();
    }

    public void ToggleSelection(int id)
    {
        if (!_selection.Remove(id)) _selection.Add(id);
        OnSelectionChanged();
    }

    public void ClearSelection()
    {
        if (_selection.Count == 0) return;
        _selection.Clear();
        OnSelectionChanged();
    }

    private void OnSelectionChanged()
    {
        Document.History.EndMerge(); // lo que se haga con otros objetos es otro paso
        Invalidate();
        SelectionChanged?.Invoke();
    }

    public void SelectAll()
    {
        SetTool(ToolKind.Select);
        SelectMany(Document.State.Objects.Select(o => o.Id), add: false);
    }

    public void DeleteSelection()
    {
        if (_selection.Count > 0) Commit(Document.State.Remove(_selection.ToArray()));
    }

    public RectF SelectionFrame() => FrameOf(SelectedObjects());

    internal static RectF FrameOf(List<Annotation> objects) =>
        objects.Count == 0 ? RectF.Empty : objects.Select(o => o.Frame).Aggregate((a, b) => a.Union(b));

    /// <summary>Tiradores de la selección en coordenadas de imagen: extremos para una línea, 8 para el resto.</summary>
    public List<(Handle Kind, Vector2 Point)> SelectionHandles() => HandlesOf(SelectedObjects());

    private static List<(Handle Kind, Vector2 Point)> HandlesOf(List<Annotation> objects)
    {
        if (objects.Count == 0) return [];
        if (objects is [LineObject line]) return [(Handle.Start, line.Start), (Handle.End, line.End)];
        return FrameHandles(FrameOf(objects));
    }

    public static List<(Handle Kind, Vector2 Point)> FrameHandles(RectF f)
    {
        var c = f.Center;
        float cx = c.X, cy = c.Y;
        return
        [
            (Handle.TopLeft, new(f.Left, f.Top)), (Handle.Top, new(cx, f.Top)), (Handle.TopRight, new(f.Right, f.Top)),
            (Handle.Right, new(f.Right, cy)), (Handle.BottomRight, new(f.Right, f.Bottom)), (Handle.Bottom, new(cx, f.Bottom)),
            (Handle.BottomLeft, new(f.Left, f.Bottom)), (Handle.Left, new(f.Left, cy)),
        ];
    }

    /// <summary>Lados que mueve un tirador del marco: -1 izquierda o arriba, 1 derecha o abajo, 0 ninguno.</summary>
    public static (int X, int Y) SidesOf(Handle h) => h switch
    {
        Handle.TopLeft => (-1, -1),
        Handle.Top => (0, -1),
        Handle.TopRight => (1, -1),
        Handle.Right => (1, 0),
        Handle.BottomRight => (1, 1),
        Handle.Bottom => (0, 1),
        Handle.BottomLeft => (-1, 1),
        Handle.Left => (-1, 0),
        _ => (0, 0),
    };

    public static Handle HandleAt(IEnumerable<(Handle Kind, Vector2 Point)> handles, Vector2 p, float tolerance)
    {
        var best = Handle.None;
        float bestDistance = tolerance;
        foreach (var (kind, point) in handles)
        {
            float d = MathF.Max(MathF.Abs(point.X - p.X), MathF.Abs(point.Y - p.Y));
            if (d <= bestDistance)
            {
                best = kind;
                bestDistance = d;
            }
        }
        return best;
    }

    public static InputSystemCursorShape CursorForHandle(Handle h) => h switch
    {
        Handle.TopLeft or Handle.BottomRight => InputSystemCursorShape.SizeNorthwestSoutheast,
        Handle.TopRight or Handle.BottomLeft => InputSystemCursorShape.SizeNortheastSouthwest,
        Handle.Left or Handle.Right => InputSystemCursorShape.SizeWestEast,
        Handle.Top or Handle.Bottom => InputSystemCursorShape.SizeNorthSouth,
        Handle.Start or Handle.End => InputSystemCursorShape.Cross,
        _ => InputSystemCursorShape.Arrow,
    };

    /// <summary>Tolerancia de clic en píxeles de imagen, constante en pantalla.</summary>
    public float Tolerance(float dips = 5) => View.ToDocumentLength(dips);

    // ---------------------------------------------------------------- Vista

    /// <summary>
    /// Zona visible del documento: la imagen entera al recortar; si no, la zona exportada con su
    /// borde y sombra (lo que se ve es exactamente lo que se exporta).
    /// </summary>
    public RectF ContentRect => RectF.From(_tool.ShowsFullImage ? Document.ImageBounds : Document.PresentedBounds);

    public void ZoomStep(int direction, Vector2? anchor = null)
    {
        View.ZoomStep(direction, anchor ?? View.Size / 2);
        OnViewChanged();
    }

    public void ZoomFit()
    {
        View.Fit(ContentRect);
        OnViewChanged();
    }

    /// <summary>Vuelve a encajar la imagen si ha cambiado lo que se ve de ella y está ajustada a la ventana.</summary>
    private void RefitIfNeeded()
    {
        if (View.FitMode) ZoomFit();
    }

    public void ZoomActual()
    {
        View.ActualSize(ContentRect);
        OnViewChanged();
    }

    /// <summary>Desplaza la vista si el objeto elegido con el teclado queda fuera de la ventana.</summary>
    public void EnsureVisible(RectF area)
    {
        var center = View.ToScreen(area.Center);
        if (center.X >= 0 && center.Y >= 0 && center.X <= View.Size.X && center.Y <= View.Size.Y) return;
        View.PanBy(View.Size / 2 - center);
        View.SnapPan();
        OnViewChanged();
    }

    private void OnViewChanged()
    {
        _tool.OnViewChanged();
        Invalidate();
        ViewChanged?.Invoke();
    }

    private void OnLayoutChanged()
    {
        if (XamlRoot is null || ActualWidth <= 0) return;
        View.DpiScale = (float)XamlRoot.RasterizationScale;
        View.Size = new Vector2((float)ActualWidth, (float)ActualHeight);
        if (_firstLayout || View.FitMode)
        {
            _firstLayout = false;
            View.Fit(ContentRect);
        }
        OnViewChanged();
    }

    public void SetSpaceDown(bool down)
    {
        _spaceDown = down;
        if (!_panning) SetCursor(down ? InputSystemCursorShape.Hand : _tool.Cursor);
    }

    // ---------------------------------------------------------------- Ratón

    public void SetCursor(InputSystemCursorShape shape)
    {
        if (!_cursors.TryGetValue(shape, out var cursor))
        {
            cursor = InputSystemCursor.Create(shape);
            _cursors[shape] = cursor;
        }
        ProtectedCursor = cursor;
    }

    /// <summary>True si el origen del evento está dentro de un elemento superpuesto (p. ej. el TextBox de edición).</summary>
    private bool IsFromOverlayChild(DependencyObject? source)
    {
        for (var node = source; node is not null && !ReferenceEquals(node, this); node = VisualTreeHelper.GetParent(node))
        {
            if (VisualTreeHelper.GetParent(node) is { } parent && ReferenceEquals(parent, Overlay)) return true;
        }
        return false;
    }

    private static Vector2 ToVector(Point p) => new((float)p.X, (float)p.Y);

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (IsFromOverlayChild(e.OriginalSource as DependencyObject)) return; // clic en el cuadro de texto
        var point = e.GetCurrentPoint(this);
        var pos = ToVector(point.Position);
        var props = point.Properties;
        _canvas.Focus(FocusState.Pointer);

        if (props.IsMiddleButtonPressed || (props.IsLeftButtonPressed && _spaceDown))
        {
            _panning = true;
            _panLast = pos;
            CapturePointer(e.Pointer);
            SetCursor(InputSystemCursorShape.SizeAll);
            e.Handled = true;
            return;
        }
        if (!props.IsLeftButtonPressed) return;

        _toolDown = true;
        _strokeStart = System.Diagnostics.Stopwatch.GetTimestamp();
        CapturePointer(e.Pointer);
        _tool.OnPressed(View.ToDocument(pos), Modifiers.From(e.KeyModifiers));
        e.Handled = true;
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var pos = ToVector(e.GetCurrentPoint(this).Position);
        var doc = View.ToDocument(pos);
        CursorMoved?.Invoke(doc);
        if (_panning)
        {
            View.PanBy(pos - _panLast);
            _panLast = pos;
            OnViewChanged();
            return;
        }
        _tool.OnMoved(doc, Modifiers.From(e.KeyModifiers), _toolDown);
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        var pos = ToVector(e.GetCurrentPoint(this).Position);
        if (_toolDown && !_panning) _tool.OnReleased(View.ToDocument(pos), Modifiers.From(e.KeyModifiers));
        EndPointer();
        ReleasePointerCaptures();
    }

    private void EndPointer()
    {
        if (_panning)
        {
            _panning = false;
            View.SnapPan();
            SetCursor(_spaceDown ? InputSystemCursorShape.Hand : _tool.Cursor);
            Invalidate();
        }
        if (_toolDown)
        {
            _toolDown = false;
            _strokeMsTotal += System.Diagnostics.Stopwatch.GetElapsedTime(_strokeStart).TotalMilliseconds;
            _tool.OnPointerEnded();
        }
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(this);
        int delta = point.Properties.MouseWheelDelta;
        var mods = Modifiers.From(e.KeyModifiers);
        if (mods.Ctrl)
        {
            ZoomStep(Math.Sign(delta), ToVector(point.Position));
        }
        else
        {
            float step = delta / 120f * 60f;
            bool horizontal = point.Properties.IsHorizontalMouseWheel || mods.Shift;
            View.PanBy(horizontal ? new Vector2(point.Properties.IsHorizontalMouseWheel ? -step : step, 0) : new Vector2(0, step));
            View.SnapPan();
            OnViewChanged();
        }
        e.Handled = true;
    }

    /// <summary>Teclas que dependen de la herramienta (Enter, Esc, flechas). Devuelve true si la consume.</summary>
    public bool HandleKey(VirtualKey key, Modifiers mods) => _tool.OnKeyDown(key, mods);

    public void FocusCanvas() => _canvas.Focus(FocusState.Programmatic);

    public bool HasFocus => _canvas.FocusState != FocusState.Unfocused;

    // ---------------------------------------------------------------- Dibujo

    public void Invalidate() => _canvas.Invalidate();

    private void OnCreateResources(CanvasControl sender, CanvasCreateResourcesEventArgs args)
    {
        _base?.Dispose();
        _compositor?.Dispose();
        _base = RenderDevice.ToCanvasBitmap(sender, Document.BaseImage);
        _baseSource = Document.BaseImage;
        _compositor = new RedactionCompositor(sender);
    }

    // Estadísticas de fotogramas (60 fps al dibujar). Se registran al cerrar el editor.
    private int _frames, _slowFrames, _strokeFrames;
    private double _drawMsTotal, _drawMsMax, _strokeMsTotal;
    private long _strokeStart;

    /// <summary>Resumen de rendimiento del dibujo, para el registro.</summary>
    public string FrameStats =>
        _frames == 0 ? "sin fotogramas" :
        $"{_frames} fotogramas, dibujo medio {_drawMsTotal / _frames:0.0} ms, máx {_drawMsMax:0.0} ms, " +
        $"{_slowFrames} por encima de 16,7 ms" +
        (_strokeMsTotal > 0 ? $"; durante trazos {_strokeFrames / (_strokeMsTotal / 1000):0} fps" : "");

    private void OnDraw(CanvasControl sender, CanvasDrawEventArgs args)
    {
        if (BaseBitmap is not { } baseBitmap) return;
        long drawStart = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            DrawFrame(args, baseBitmap);
        }
        finally
        {
            double ms = System.Diagnostics.Stopwatch.GetElapsedTime(drawStart).TotalMilliseconds;
            _frames++;
            _drawMsTotal += ms;
            _drawMsMax = Math.Max(_drawMsMax, ms);
            if (ms > 1000.0 / 60) _slowFrames++;
            if (_toolDown) _strokeFrames++;
        }
    }

    private void DrawFrame(CanvasDrawEventArgs args, CanvasBitmap baseImage)
    {
        var ds = args.DrawingSession;
        var fullImage = _tool.ShowsFullImage;
        var visible = ContentRect;
        var content = fullImage ? Document.ImageBounds : Document.OutputBounds;
        var presentation = fullImage ? Presentation.None : Document.State.Presentation;

        ds.Transform = View.Matrix;
        if (presentation.IsNone)
        {
            // Marco sutil alrededor de la imagen para distinguirla del fondo de la ventana.
            float px = View.ToDocumentLength(1);
            ds.DrawRectangle(new Rect(visible.X - px, visible.Y - px, visible.Width + 2 * px, visible.Height + 2 * px),
                UiKit.Tint(60), px);
        }

        var interpolation = View.Zoom switch
        {
            >= 2 => CanvasImageInterpolation.NearestNeighbor,
            >= 0.999f and <= 1.001f => CanvasImageInterpolation.NearestNeighbor,
            > 1 => CanvasImageInterpolation.Linear,
            _ => CanvasImageInterpolation.HighQualityCubic,
        };
        IEnumerable<Annotation> visibleObjects = Document.State.Objects;
        if (Hidden.Count > 0) visibleObjects = visibleObjects.Where(o => !Hidden.Contains(o.Id));
        if (_tool.Preview is { } preview) visibleObjects = visibleObjects.Append(preview);
        var objects = visibleObjects as IReadOnlyList<Annotation> ?? visibleObjects.ToList();

        DocumentRenderer.DrawPresentation(ds, _canvas, content, presentation,
            inner => DocumentRenderer.DrawScene(inner, baseImage, objects, interpolation, _compositor));
        _tool.DrawDocument(ds);

        ds.Transform = Matrix3x2.Identity;
        if (_tool.ShowsSelection) DrawSelection(ds);
        _tool.DrawScreen(ds);

        if (!_firstDraw)
        {
            _firstDraw = true;
            FirstDraw?.Invoke();
        }
    }

    private void DrawSelection(CanvasDrawingSession ds)
    {
        var objects = SelectedObjects();
        if (objects.Count == 0) return;
        foreach (var o in objects)
        {
            if (o is LineObject) continue;
            DrawScreenRect(ds, o.Frame, Accent, 1, Dashed);
        }
        if (objects.Count > 1) DrawScreenRect(ds, FrameOf(objects), Accent, 1, null);
        foreach (var (_, point) in HandlesOf(objects)) DrawHandle(ds, View.ToScreen(point));
    }

    public void DrawScreenRect(CanvasDrawingSession ds, RectF docRect, Color color, float width, CanvasStrokeStyle? style)
    {
        var a = View.ToScreen(docRect.TopLeft);
        var b = View.ToScreen(docRect.BottomRight);
        var r = new Rect(MathF.Round(a.X) + 0.5f, MathF.Round(a.Y) + 0.5f, MathF.Max(1, MathF.Round(b.X - a.X)), MathF.Max(1, MathF.Round(b.Y - a.Y)));
        if (style is null) ds.DrawRectangle(r, color, width);
        else ds.DrawRectangle(r, color, width, style);
    }

    public static void DrawHandle(CanvasDrawingSession ds, Vector2 center)
    {
        float h = HandleSizeDips / 2;
        var r = new Rect(MathF.Round(center.X - h) + 0.5f, MathF.Round(center.Y - h) + 0.5f, HandleSizeDips, HandleSizeDips);
        ds.FillRectangle(r, Colors.White);
        ds.DrawRectangle(r, Accent, 1);
    }
}
