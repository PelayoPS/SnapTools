using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Localization;
using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>
/// Controlador del overlay de selección. Mantiene el estado en coordenadas del escritorio
/// virtual y crea una <see cref="OverlayMonitorWindow"/> por monitor que solo se encarga de pintar.
/// </summary>
public sealed class SelectionOverlay : IDisposable
{
    private enum DragKind { None, Pending, Create, Move, Resize }

    internal enum Handle { None, TopLeft, Top, TopRight, Right, BottomRight, Bottom, BottomLeft, Left, Inside }

    private const int DragThreshold = 3;
    internal const int MagnifierCells = 15;

    private readonly List<OverlayMonitorWindow> _windows = [];
    private List<PixelRect> _lastVisual = [];
    private ScreenSnapshot? _snapshot;
    private PerfTimer _sinceTrigger;
    private int _pendingFirstPaint;

    private DragKind _drag;
    private int _pressedQuick = -1;
    private readonly Dictionary<nint, List<PixelRect>> _childRects = [];
    private List<Target>? _targets;
    private int _targetIndex = -1;
    private Handle _resizeHandle;
    private PixelPoint _dragStart;
    private PixelRect _dragStartRect;

    /// <summary>Lo que se puede elegir con Tab: una ventana visible o un monitor completo (Window null).</summary>
    private sealed record Target(string Name, PixelRect Bounds, WindowInfo? Window);

    public event Action<OverlayResult>? Completed;
    public event Action<double>? FirstFrameShown;

    /// <summary>Tecla C sin Ctrl: color "#RRGGBB" del píxel bajo el cursor (OVL-03).</summary>
    public event Action<string>? ColorPicked;

    public bool IsOpen => _windows.Count > 0;

    internal OverlayOptions Options { get; private set; } = new();
    internal OverlayMode Mode { get; private set; }
    internal PixelRect Selection { get; private set; }
    internal bool HasSelection { get; private set; }
    internal PixelPoint Cursor { get; private set; }
    internal WindowInfo? HoverWindow { get; private set; }
    internal PixelRect HoverRect { get; private set; }
    internal bool IsCreating => _drag == DragKind.Create;
    internal ScreenSnapshot Snapshot => _snapshot ?? throw new InvalidOperationException("Overlay cerrado");

    /// <summary>Botones de la barra rápida (OVL-07): acción, icono (Segoe MDL2) y texto de ayuda.</summary>
    internal static readonly (OverlayAction Action, string Glyph, Func<string> Tip)[] QuickButtons =
    [
        (OverlayAction.Copy, "\uE8C8", () => Strings.QuickCopy),
        (OverlayAction.Save, "\uE74E", () => Strings.QuickSave),
        (OverlayAction.Edit, "\uE70F", () => Strings.QuickEdit),
        (OverlayAction.Ocr, "\uE8D2", () => Strings.QuickOcr),
        (OverlayAction.Pin, "\uE718", () => Strings.QuickPin),
        (OverlayAction.Cancel, "\uE711", () => Strings.QuickCancel),
    ];

    internal bool QuickBarVisible => Options.ShowQuickBar && HasSelection && Mode == OverlayMode.Region && _drag is DragKind.None;

    /// <summary>Botón de la barra rápida bajo el cursor, o -1.</summary>
    internal int QuickHover => QuickBarVisible ? QuickIndexAt(Cursor) : -1;

    public void Show(ScreenSnapshot snapshot, OverlayOptions options, PerfTimer sinceTrigger)
    {
        if (IsOpen) return;
        _snapshot = snapshot;
        _sinceTrigger = sinceTrigger;
        Options = options;
        Mode = options.InitialMode;
        HasSelection = false;
        Selection = PixelRect.Empty;
        _drag = DragKind.None;
        _pressedQuick = -1;
        _childRects.Clear();
        _targets = null;
        _targetIndex = -1;
        Cursor = Monitors.CursorPosition();
        UpdateHover();
        GdiKit.RefreshColors();

        _pendingFirstPaint = snapshot.Monitors.Count;
        foreach (var m in snapshot.Monitors) _windows.Add(new OverlayMonitorWindow(this, m, OnFirstPaint));

        // Primero el monitor del cursor (activo, recibe el teclado); después el resto sin activar.
        foreach (var w in _windows.OrderByDescending(w => w.Bounds.Contains(Cursor)))
        {
            w.ShowAndPaint(activate: w.Bounds.Contains(Cursor));
        }
        _lastVisual = VisualRects();
    }

    private void OnFirstPaint()
    {
        if (--_pendingFirstPaint != 0) return;
        var ms = _sinceTrigger.ElapsedMs;
        Log.Info($"Overlay: primer frame en todos los monitores en {ms:F1} ms");
        FirstFrameShown?.Invoke(ms);
    }

    // ---------------------------------------------------------------- Ratón

    internal void OnMouseMove()
    {
        if (!IsOpen) return;
        var p = Monitors.CursorPosition();
        if (p == Cursor && _drag == DragKind.None) return;
        Cursor = p;
        _targetIndex = -1; // el ratón manda: el siguiente Tab vuelve a empezar
        var vb = Snapshot.VirtualBounds;

        switch (_drag)
        {
            case DragKind.Pending when Math.Abs(p.X - _dragStart.X) >= DragThreshold || Math.Abs(p.Y - _dragStart.Y) >= DragThreshold:
                _drag = DragKind.Create;
                HasSelection = true;
                goto case DragKind.Create;
            case DragKind.Create:
            {
                // Bordes exclusivos: el que se mueve es el del lado del cursor.
                int x = p.X >= _dragStart.X ? p.X + 1 : p.X, y = p.Y >= _dragStart.Y ? p.Y + 1 : p.Y;
                if (SnapActive) (x, y) = (EdgeSnapper.SnapX(x, p.Y, SnapRects(), SnapThreshold), EdgeSnapper.SnapY(p.X, y, SnapRects(), SnapThreshold));
                int ax = p.X >= _dragStart.X ? _dragStart.X : _dragStart.X + 1, ay = p.Y >= _dragStart.Y ? _dragStart.Y : _dragStart.Y + 1;
                Selection = PixelRect.FromEdges(Math.Min(ax, x), Math.Min(ay, y), Math.Max(Math.Max(ax, x), Math.Min(ax, x) + 1), Math.Max(Math.Max(ay, y), Math.Min(ay, y) + 1)).Intersect(vb);
                break;
            }
            case DragKind.Move:
            {
                var moved = _dragStartRect.Offset(p.X - _dragStart.X, p.Y - _dragStart.Y);
                if (SnapActive)
                {
                    var (sx, sy) = EdgeSnapper.SnapMove(moved, SnapRects(), SnapThreshold);
                    moved = moved.Offset(sx, sy);
                }
                Selection = ClampInside(moved, vb);
                break;
            }
            case DragKind.Resize:
            {
                var resized = Resize(_dragStartRect, _resizeHandle, p.X - _dragStart.X, p.Y - _dragStart.Y);
                Selection = (SnapActive ? SnapEdges(resized, _resizeHandle) : resized).Intersect(vb);
                break;
            }
        }
        UpdateHover();
        Refresh();
    }

    internal void OnMouseDown(OverlayMonitorWindow window)
    {
        User32.SetCapture(window.Handle);
        Cursor = Monitors.CursorPosition();
        _dragStart = Cursor;
        if (Mode == OverlayMode.Window) return;

        _pressedQuick = QuickHover;
        if (_pressedQuick >= 0) return; // clic en la barra rápida: no empieza ningún arrastre

        var hit = HasSelection ? HitTest(Cursor) : Handle.None;
        _dragStartRect = Selection;
        if (hit == Handle.Inside)
        {
            _drag = DragKind.Move;
        }
        else if (hit != Handle.None)
        {
            _drag = DragKind.Resize;
            _resizeHandle = hit;
        }
        else
        {
            _drag = DragKind.Pending;
        }
    }

    internal void OnMouseUp()
    {
        var drag = _drag;
        _drag = DragKind.None;
        User32.ReleaseCapture();

        if (Mode == OverlayMode.Window)
        {
            if (!HoverRect.IsEmpty) Finish(OverlayAction.Confirm);
            return;
        }

        if (_pressedQuick >= 0)
        {
            int pressed = _pressedQuick;
            _pressedQuick = -1;
            if (QuickIndexAt(Cursor) == pressed) Finish(QuickButtons[pressed].Action);
            return;
        }

        if (drag == DragKind.Pending)
        {
            // Clic sin arrastrar: selecciona la ventana (o el monitor) bajo el cursor.
            if (HoverRect.IsEmpty) return;
            Selection = HoverRect;
            HasSelection = true;
            UpdateHover();
            Refresh();
        }
        if (drag is DragKind.Pending or DragKind.Create && HasSelection && Options.ConfirmOnMouseUp)
        {
            Finish(OverlayAction.Confirm);
            return;
        }
        Refresh();
    }

    internal void OnDoubleClick()
    {
        if (HasSelection && Selection.Contains(Cursor)) Finish(OverlayAction.Confirm);
        else if (Mode == OverlayMode.Window && !HoverRect.IsEmpty) Finish(OverlayAction.Confirm);
    }

    internal void OnRightUp()
    {
        if (HasSelection && _drag == DragKind.None)
        {
            HasSelection = false;
            Selection = PixelRect.Empty;
            _targetIndex = -1;
            UpdateHover();
            Refresh();
            return;
        }
        Finish(OverlayAction.Cancel);
    }

    internal void OnCaptureLost()
    {
        if (_drag is DragKind.Create or DragKind.Move or DragKind.Resize or DragKind.Pending)
        {
            _drag = DragKind.None;
            Refresh();
        }
    }

    // ---------------------------------------------------------------- Teclado (OVL-04, OVL-06)

    internal void OnKeyDown(int vk)
    {
        bool ctrl = User32.GetKeyState(VK.CONTROL) < 0;
        bool shift = User32.GetKeyState(VK.SHIFT) < 0;
        int step = shift ? 10 : 1;

        switch (vk)
        {
            case VK.ESCAPE:
                Finish(OverlayAction.Cancel);
                return;
            case VK.RETURN:
                if (HasSelection || !HoverRect.IsEmpty) Finish(OverlayAction.Confirm);
                return;
            case VK.SPACE:
                Mode = Mode == OverlayMode.Region ? OverlayMode.Window : OverlayMode.Region;
                if (Mode == OverlayMode.Window)
                {
                    HasSelection = false;
                    Selection = PixelRect.Empty;
                }
                _targetIndex = -1;
                UpdateHover();
                Refresh();
                Announce(AccessibleName());
                return;
            case VK.TAB:
                if (_drag == DragKind.None) CycleTarget(backwards: shift);
                return;
            case 'C' when ctrl:
                if (HasSelection || !HoverRect.IsEmpty) Finish(OverlayAction.Copy);
                return;
            case 'S' when ctrl:
                if (HasSelection || !HoverRect.IsEmpty) Finish(OverlayAction.Save);
                return;
            case 'T' when !ctrl:
                if (HasSelection || !HoverRect.IsEmpty) Finish(OverlayAction.Ocr);
                return;
            case 'P' when !ctrl:
                if (HasSelection || !HoverRect.IsEmpty) Finish(OverlayAction.Pin);
                return;
            case 'E' when !ctrl:
                if (HasSelection || !HoverRect.IsEmpty) Finish(OverlayAction.Edit);
                return;
            case 'C':
                var color = ColorText(Cursor);
                ColorPicked?.Invoke(color);
                Announce(Strings.ColorCopied(color));
                return;
            case VK.LEFT or VK.RIGHT or VK.UP or VK.DOWN:
                int dx = vk == VK.LEFT ? -step : vk == VK.RIGHT ? step : 0;
                int dy = vk == VK.UP ? -step : vk == VK.DOWN ? step : 0;
                if (HasSelection && Mode == OverlayMode.Region)
                {
                    var vb = Snapshot.VirtualBounds;
                    Selection = ctrl
                        ? PixelRect.FromEdges(Selection.Left, Selection.Top,
                            Math.Max(Selection.Left + 1, Selection.Right + dx), Math.Max(Selection.Top + 1, Selection.Bottom + dy)).Intersect(vb)
                        : ClampInside(Selection.Offset(dx, dy), vb);
                    Refresh();
                    Announce(DescribeSelection());
                }
                else
                {
                    // Sin selección, las flechas mueven el cursor con precisión de píxel.
                    User32.SetCursorPos(Cursor.X + dx, Cursor.Y + dy);
                }
                return;
        }
    }

    /// <summary>
    /// Tab y Mayús+Tab recorren las ventanas visibles, de la más alta a la más baja, y los monitores
    /// (NFR-09). En modo región quedan como selección ajustable con las flechas; en modo ventana, resaltadas.
    /// </summary>
    private void CycleTarget(bool backwards)
    {
        _targets ??= FindTargets();
        if (_targetIndex < 0 && Mode == OverlayMode.Window) _targetIndex = _targets.FindIndex(t => t.Bounds == HoverRect);
        _targetIndex = VisibleTargets.Next(_targets.Count, _targetIndex, backwards);
        if (_targetIndex < 0) return;

        var target = _targets[_targetIndex];
        if (Mode == OverlayMode.Region)
        {
            Selection = target.Bounds;
            HasSelection = true;
            UpdateHover();
        }
        else
        {
            HoverWindow = target.Window;
            HoverRect = target.Bounds;
        }
        Refresh();
        Announce(Strings.TargetDescription(target.Name, target.Bounds.Width, target.Bounds.Height, _targetIndex + 1, _targets.Count));
    }

    private List<Target> FindTargets()
    {
        var windows = Snapshot.Windows.Where(w => !w.IsMinimized).ToList();
        var bounds = windows.Select(w => w.Bounds.Intersect(Snapshot.VirtualBounds)).ToList();
        var targets = VisibleTargets.Find(bounds)
            .Where(i => !WindowEnumerator.IsDesktopBackground(windows[i]))
            .Select(i => new Target(string.IsNullOrWhiteSpace(windows[i].Title) ? Strings.UntitledWindow : windows[i].Title, bounds[i], windows[i]))
            .ToList();
        for (int i = 0; i < Snapshot.Monitors.Count; i++)
        {
            targets.Add(new Target(Strings.MonitorName(i + 1), Snapshot.Monitors[i].Monitor.Bounds, null));
        }
        return targets;
    }

    // ---------------------------------------------------------------- Lector de pantalla (NFR-09)

    /// <summary>Qué hace el overlay y con qué teclas: es lo que se oye al abrirse.</summary>
    internal string AccessibleName() => Mode == OverlayMode.Window ? Strings.OverlayNameWindow : Strings.OverlayNameRegion;

    private string DescribeSelection() => Strings.SelectionDescription(Selection.Width, Selection.Height, Selection.X, Selection.Y);

    private void Announce(string text)
    {
        if (IsOpen) Accessibility.Announce(_windows[0].Handle, text);
    }

    /// <summary>Color "#RRGGBB" del píxel.</summary>
    internal string ColorText(PixelPoint p) => ArgbColor.FromBgra(Snapshot.PixelAt(p)).WithAlpha(255).ToString();

    // ---------------------------------------------------------------- Geometría

    internal Handle HitTest(PixelPoint p)
    {
        if (!HasSelection) return Handle.None;
        double scale = ScaleAt(p);
        int tol = (int)Math.Ceiling(HandleSize(scale) / 2.0 + 3 * scale);
        var s = Selection;

        bool nearL = Math.Abs(p.X - s.Left) <= tol, nearR = Math.Abs(p.X - (s.Right - 1)) <= tol;
        bool nearT = Math.Abs(p.Y - s.Top) <= tol, nearB = Math.Abs(p.Y - (s.Bottom - 1)) <= tol;
        bool inX = p.X >= s.Left - tol && p.X <= s.Right - 1 + tol;
        bool inY = p.Y >= s.Top - tol && p.Y <= s.Bottom - 1 + tol;

        if (nearT && nearL) return Handle.TopLeft;
        if (nearT && nearR) return Handle.TopRight;
        if (nearB && nearL) return Handle.BottomLeft;
        if (nearB && nearR) return Handle.BottomRight;
        if (nearT && inX) return Handle.Top;
        if (nearB && inX) return Handle.Bottom;
        if (nearL && inY) return Handle.Left;
        if (nearR && inY) return Handle.Right;
        return s.Contains(p) ? Handle.Inside : Handle.None;
    }

    internal int CursorFor(PixelPoint p)
    {
        if (Mode == OverlayMode.Window || QuickHover >= 0) return IDC.HAND;
        return (_drag == DragKind.Resize ? _resizeHandle : HitTest(p)) switch
        {
            Handle.TopLeft or Handle.BottomRight => IDC.SIZENWSE,
            Handle.TopRight or Handle.BottomLeft => IDC.SIZENESW,
            Handle.Left or Handle.Right => IDC.SIZEWE,
            Handle.Top or Handle.Bottom => IDC.SIZENS,
            Handle.Inside => IDC.SIZEALL,
            _ => IDC.CROSS,
        };
    }

    private static PixelRect Resize(PixelRect r, Handle h, int dx, int dy)
    {
        int l = r.Left, t = r.Top, rr = r.Right, b = r.Bottom;
        if (h is Handle.TopLeft or Handle.Left or Handle.BottomLeft) l += dx;
        if (h is Handle.TopRight or Handle.Right or Handle.BottomRight) rr += dx;
        if (h is Handle.TopLeft or Handle.Top or Handle.TopRight) t += dy;
        if (h is Handle.BottomLeft or Handle.Bottom or Handle.BottomRight) b += dy;
        var result = PixelRect.FromPoints(new(l, t), new(rr, b));
        return result with { Width = Math.Max(1, result.Width), Height = Math.Max(1, result.Height) };
    }

    private static PixelRect ClampInside(PixelRect r, PixelRect bounds)
    {
        int x = Math.Clamp(r.X, bounds.Left, Math.Max(bounds.Left, bounds.Right - r.Width));
        int y = Math.Clamp(r.Y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - r.Height));
        return new PixelRect(x, y, Math.Min(r.Width, bounds.Width), Math.Min(r.Height, bounds.Height));
    }

    // ---------------------------------------------------------------- Imán (OVL-05)

    /// <summary>Activo según la opción; Alt lo desactiva mientras se mantiene pulsada.</summary>
    private bool SnapActive => Options.SnapToEdges && User32.GetKeyState(VK.MENU) >= 0;

    private int SnapThreshold => (int)Math.Round(8 * ScaleAt(Cursor));

    /// <summary>Bordes candidatos: ventanas visibles, monitores y controles de la ventana bajo el cursor.</summary>
    private IEnumerable<PixelRect> SnapRects()
    {
        foreach (var w in Snapshot.Windows)
        {
            if (!w.IsMinimized) yield return w.Bounds;
        }
        foreach (var m in Snapshot.Monitors) yield return m.Monitor.Bounds;
        if (Snapshot.WindowAt(Cursor) is { } under)
        {
            if (!_childRects.TryGetValue(under.Handle, out var children))
            {
                children = WindowEnumerator.ChildRects(under.Handle);
                _childRects[under.Handle] = children;
            }
            foreach (var c in children) yield return c;
        }
    }

    private PixelRect SnapEdges(PixelRect r, Handle h)
    {
        var rects = SnapRects().ToList();
        int t = SnapThreshold;
        var (cx, cy) = r.Center;
        int l = r.Left, top = r.Top, right = r.Right, b = r.Bottom;
        if (h is Handle.TopLeft or Handle.Left or Handle.BottomLeft) l = EdgeSnapper.SnapX(l, cy, rects, t);
        if (h is Handle.TopRight or Handle.Right or Handle.BottomRight) right = EdgeSnapper.SnapX(right, cy, rects, t);
        if (h is Handle.TopLeft or Handle.Top or Handle.TopRight) top = EdgeSnapper.SnapY(cx, top, rects, t);
        if (h is Handle.BottomLeft or Handle.Bottom or Handle.BottomRight) b = EdgeSnapper.SnapY(cx, b, rects, t);
        return right > l && b > top ? PixelRect.FromEdges(l, top, right, b) : r;
    }

    private void UpdateHover()
    {
        if (HasSelection && Mode == OverlayMode.Region)
        {
            HoverWindow = null;
            HoverRect = PixelRect.Empty;
            return;
        }
        HoverWindow = Snapshot.WindowAt(Cursor);
        HoverRect = HoverWindow is not null
            ? HoverWindow.Bounds.Intersect(Snapshot.VirtualBounds)
            : Snapshot.MonitorAt(Cursor).Monitor.Bounds;
    }

    internal double ScaleAt(PixelPoint p) => Snapshot.MonitorAt(p).Monitor.Scale;

    internal static int HandleSize(double scale) => (int)Math.Round(7 * scale) | 1;

    // ---------------------------------------------------------------- Elementos visuales (coordenadas virtuales)

    internal PixelRect LabelRect()
    {
        if (!HasSelection) return PixelRect.Empty;
        var monitor = Snapshot.MonitorAt(Selection.TopLeft).Monitor;
        double s = monitor.Scale;
        int w = (int)(120 * s), h = (int)(26 * s), gap = (int)(8 * s);
        int y = Selection.Top - h - gap;
        if (y < monitor.Bounds.Top) y = Selection.Top + gap; // sin sitio arriba: dentro de la selección
        int x = Math.Clamp(Selection.Left, monitor.Bounds.Left, monitor.Bounds.Right - w);
        return new PixelRect(x, y, w, h);
    }

    internal int MagnifierCellSize() => (int)Math.Round(8 * ScaleAt(Cursor));

    internal PixelRect MagnifierRect()
    {
        if (!Options.ShowMagnifier || _drag == DragKind.Move || QuickHover >= 0) return PixelRect.Empty;
        var monitor = Snapshot.MonitorAt(Cursor).Monitor;
        double s = monitor.Scale;
        int box = MagnifierCells * MagnifierCellSize();
        int infoH = (int)(66 * s); // tres líneas: coordenadas, HEX y RGB (OVL-03)
        int w = box, h = box + infoH, off = (int)(24 * s);
        int x = Cursor.X + off, y = Cursor.Y + off;
        if (x + w > monitor.Bounds.Right) x = Cursor.X - off - w;
        if (y + h > monitor.Bounds.Bottom) y = Cursor.Y - off - h;
        return new PixelRect(x, y, w, h);
    }

    // ---------------------------------------------------------------- Barra rápida (OVL-07)

    internal int QuickButtonSize() => (int)Math.Round(34 * ScaleAt(Selection.TopLeft));

    /// <summary>Debajo de la selección, alineada a la derecha; si no cabe, encima; si tampoco, dentro.</summary>
    internal PixelRect QuickBarRect()
    {
        if (!QuickBarVisible) return PixelRect.Empty;
        var monitor = Snapshot.MonitorAt(new PixelPoint(Selection.Right - 1, Selection.Bottom - 1)).Monitor;
        double s = monitor.Scale;
        int pad = (int)Math.Round(4 * s), gap = (int)Math.Round(8 * s);
        int w = QuickButtons.Length * QuickButtonSize() + 2 * pad, h = QuickButtonSize() + 2 * pad;
        var mb = monitor.Bounds;
        int x = Math.Clamp(Selection.Right - w, mb.Left, mb.Right - w);
        int y = Selection.Bottom + gap;
        if (y + h > mb.Bottom)
        {
            y = Selection.Top - gap - h;
            // Encima está la etiqueta de tamaño: se alinea a la derecha para no pisarla.
            if (y < mb.Top) y = Selection.Bottom - gap - h;
        }
        return new PixelRect(x, y, w, h);
    }

    internal PixelRect QuickButtonRect(int index) => QuickButtonRect(QuickBarRect(), QuickButtonSize(), index);

    private static PixelRect QuickButtonRect(PixelRect bar, int size, int index)
    {
        int pad = (bar.Height - size) / 2;
        return new PixelRect(bar.X + pad + index * size, bar.Y + pad, size, size);
    }

    private int QuickIndexAt(PixelPoint p)
    {
        var bar = QuickBarRect();
        if (bar.IsEmpty || !bar.Contains(p)) return -1;
        int size = QuickButtonSize();
        for (int i = 0; i < QuickButtons.Length; i++)
        {
            if (QuickButtonRect(bar, size, i).Contains(p)) return i;
        }
        return -1;
    }

    /// <summary>Texto de ayuda del botón bajo el cursor, junto a la barra.</summary>
    internal PixelRect QuickTipRect()
    {
        if (QuickHover < 0) return PixelRect.Empty;
        var bar = QuickBarRect();
        double s = ScaleAt(bar.TopLeft);
        int w = (int)(200 * s), h = (int)(26 * s), gap = (int)(6 * s);
        var mb = Snapshot.MonitorAt(bar.TopLeft).Monitor.Bounds;
        int y = bar.Bottom + gap + h <= mb.Bottom ? bar.Bottom + gap : bar.Top - gap - h;
        return new PixelRect(Math.Clamp(bar.Right - w, mb.Left, mb.Right - w), y, w, h);
    }

    internal string HintText() =>
        Mode == OverlayMode.Window ? Strings.HintWindow : HasSelection ? Strings.HintSelected : Strings.HintRegion;

    internal PixelRect HintRect()
    {
        if (_drag is DragKind.Create or DragKind.Move or DragKind.Resize) return PixelRect.Empty;
        var monitor = Snapshot.MonitorAt(Cursor).Monitor;
        double s = monitor.Scale;
        int w = Math.Min(monitor.Bounds.Width - (int)(40 * s), (int)(980 * s));
        int h = (int)(34 * s);
        return new PixelRect(monitor.Bounds.X + (monitor.Bounds.Width - w) / 2, monitor.Bounds.Y + (int)(20 * s), w, h);
    }

    private List<PixelRect> VisualRects()
    {
        var rects = new List<PixelRect>(5);
        if (HasSelection)
        {
            int pad = HandleSize(ScaleAt(Selection.TopLeft)) + 4;
            rects.Add(Selection.Inflate(pad));
            rects.Add(LabelRect());
        }
        if (!HoverRect.IsEmpty) rects.Add(HoverRect.Inflate((int)Math.Ceiling(3 * ScaleAt(Cursor))));
        rects.Add(MagnifierRect());
        rects.Add(HintRect());
        rects.Add(QuickBarRect());
        rects.Add(QuickTipRect());
        return rects;
    }

    /// <summary>Invalida solo la unión de lo que se pintó antes y lo que hay que pintar ahora.</summary>
    private void Refresh()
    {
        if (!IsOpen) return;
        var now = VisualRects();
        foreach (var w in _windows)
        {
            var dirty = PixelRect.Empty;
            foreach (var r in _lastVisual.Concat(now))
            {
                if (!r.IsEmpty) dirty = dirty.Union(r.Intersect(w.Bounds));
            }
            if (!dirty.IsEmpty) w.Invalidate(RECT.From(dirty.Offset(-w.Bounds.X, -w.Bounds.Y)));
        }
        _lastVisual = now;
    }

    // ---------------------------------------------------------------- Cierre

    private void Finish(OverlayAction action)
    {
        var region = HasSelection ? Selection : HoverRect;
        var window = !HasSelection ? HoverWindow : null;
        if (action != OverlayAction.Cancel && region.IsEmpty) action = OverlayAction.Cancel;
        Close();
        Completed?.Invoke(new OverlayResult(action, region, window));
    }

    public void Close()
    {
        if (!IsOpen) return;
        User32.ReleaseCapture();
        foreach (var w in _windows) w.Dispose();
        _windows.Clear();
        _snapshot = null;
    }

    public void Dispose() => Close();
}
