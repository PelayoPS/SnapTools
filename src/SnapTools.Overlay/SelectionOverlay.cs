using SnapTools.Capture;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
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
    private Visual[] _lastVisual = [];
    private ScreenSnapshot? _snapshot;
    private PerfTimer _sinceTrigger;
    private int _pendingFirstPaint;

    private DragKind _drag;
    private int _pressedQuick = -1;
    private ModeButton? _pressedMode;
    private readonly Dictionary<nint, List<PixelRect>> _childRects = [];
    private List<Target>? _targets;
    private int _targetIndex = -1;
    private Handle _resizeHandle;
    private PixelPoint _dragStart;
    private PixelRect _dragStartRect;

    /// <summary>Lo que se puede elegir con Tab: una ventana visible o un monitor completo (Window null).</summary>
    private sealed record Target(string Name, PixelRect Bounds, WindowInfo? Window);

    /// <summary>Algo que se dibuja: dónde y de qué depende, además de su sitio, lo que se ve.</summary>
    private readonly record struct Visual(PixelRect Rect, object? State = null);

    internal sealed record ModeButton(ModeCommand Command, string Glyph, Func<OverlayOptions, string> Tip);

    public event Action<OverlayResult>? Completed;
    public event Action<double>? FirstFrameShown;

    /// <summary>Tecla C sin Ctrl: color "#RRGGBB" del píxel bajo el cursor.</summary>
    public event Action<string>? ColorPicked;

    public bool IsOpen => _windows.Count > 0;

    /// <summary>Dónde está el ratón. Los tests ponen el suyo: el escritorio en el que se ejecutan no tiene.</summary>
    internal Func<PixelPoint> CursorPosition { get; init; } = Monitors.CursorPosition;

    internal OverlayOptions Options { get; private set; } = new();
    internal OverlayMode Mode { get; private set; }
    internal PixelRect Selection { get; private set; }
    internal bool HasSelection { get; private set; }
    internal PixelPoint Cursor { get; private set; }
    internal WindowInfo? HoverWindow { get; private set; }
    internal PixelRect HoverRect { get; private set; }
    internal bool IsCreating => _drag == DragKind.Create;
    private bool IsDragging => _drag is DragKind.Create or DragKind.Move or DragKind.Resize;
    internal ScreenSnapshot Snapshot => _snapshot ?? throw new InvalidOperationException("Overlay cerrado");

    /// <summary>Barra de modos. Empieza por los dos modos, en el orden de <see cref="OverlayMode"/>.</summary>
    private static readonly ModeButton[] s_modeButtons =
    [
        new(ModeCommand.Region, "\uF407", _ => Strings.ModeRegion),
        new(ModeCommand.Window, "\uE737", _ => Strings.ModeWindow),
        new(ModeCommand.Screen, "\uE7F4", _ => Strings.ModeScreen),
        new(ModeCommand.AllScreens, "\uEBC6", _ => Strings.ModeAllScreens),
        new(ModeCommand.Timer, "\uE916", o => Strings.ModeTimer(o.TimerSeconds)),
        new(ModeCommand.Cancel, "\uE711", _ => Strings.QuickCancel),
    ];

    internal IReadOnlyList<ModeButton> ModeButtons { get; private set; } = s_modeButtons;

    /// <summary>Botón de la barra de modos bajo el cursor.</summary>
    internal ModeButton? ModeHover => ModeBar().IndexAt(Cursor) is >= 0 and var index ? ModeButtons[index] : null;

    /// <summary>Botones de la barra rápida: acción, icono (Segoe Fluent) y texto de ayuda.</summary>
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
    internal int QuickHover => QuickBar().IndexAt(Cursor);

    public void Show(ScreenSnapshot snapshot, OverlayOptions options, PerfTimer sinceTrigger)
    {
        if (IsOpen) return;
        _snapshot = snapshot;
        _sinceTrigger = sinceTrigger;
        Options = options;
        Mode = options.InitialMode;
        ClearSelection();
        _drag = DragKind.None;
        _pressedQuick = -1;
        _pressedMode = null;
        _childRects.Clear();
        _targets = null;
        _targetIndex = -1;
        // Con un solo monitor, "todos los monitores" haría lo mismo que "este monitor".
        ModeButtons = snapshot.Monitors.Count > 1 ? s_modeButtons : Array.FindAll(s_modeButtons, b => b.Command != ModeCommand.AllScreens);
        Cursor = CursorPosition();
        UpdateHover();
        GdiKit.RefreshColors();

        _pendingFirstPaint = snapshot.Monitors.Count;
        foreach (var m in snapshot.Monitors) _windows.Add(new OverlayMonitorWindow(this, m, OnFirstPaint));

        // Primero el monitor del cursor (activo, recibe el teclado); después el resto sin activar.
        foreach (var w in _windows.OrderByDescending(w => w.Bounds.Contains(Cursor)))
        {
            w.ShowAndPaint(activate: w.Bounds.Contains(Cursor));
        }
        _lastVisual = Visuals();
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
        var p = CursorPosition();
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
        Cursor = CursorPosition();
        _dragStart = Cursor;
        _pressedMode = ModeHover;
        if (_pressedMode is not null || Mode == OverlayMode.Window) return;

        _pressedQuick = QuickHover;
        if (_pressedQuick >= 0) return; // clic en la barra rápida: no empieza ningún arrastre

        var hit = HitTest(Cursor);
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

        if (_pressedMode is { } button)
        {
            _pressedMode = null;
            if (ModeHover == button) Run(button.Command);
            return;
        }

        if (Mode == OverlayMode.Window)
        {
            if (!HoverRect.IsEmpty) Finish(OverlayAction.Confirm);
            return;
        }

        if (_pressedQuick >= 0)
        {
            int pressed = _pressedQuick;
            _pressedQuick = -1;
            if (QuickHover == pressed) Finish(QuickButtons[pressed].Action);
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
        if ((HasSelection && Selection.Contains(Cursor)) || (Mode == OverlayMode.Window && !HoverRect.IsEmpty)) Finish(OverlayAction.Confirm);
    }

    internal void OnRightUp()
    {
        if (HasSelection && _drag == DragKind.None)
        {
            ClearSelection();
            _targetIndex = -1;
            UpdateHover();
            Refresh();
            return;
        }
        Finish(OverlayAction.Cancel);
    }

    internal void OnCaptureLost()
    {
        if (_drag == DragKind.None) return;
        _drag = DragKind.None;
        Refresh();
    }

    // ---------------------------------------------------------------- Teclado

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
                FinishIfTarget(OverlayAction.Confirm);
                return;
            case VK.SPACE:
                SetMode(Mode == OverlayMode.Region ? OverlayMode.Window : OverlayMode.Region);
                return;
            case >= '1' and <= '5' when !ctrl:
                Run((ModeCommand)(vk - '1'));
                return;
            case >= VK.NUMPAD0 + 1 and <= VK.NUMPAD0 + 5 when !ctrl:
                Run((ModeCommand)(vk - VK.NUMPAD0 - 1));
                return;
            case VK.TAB:
                if (_drag == DragKind.None) CycleTarget(backwards: shift);
                return;
            case 'C' when ctrl:
                FinishIfTarget(OverlayAction.Copy);
                return;
            case 'S' when ctrl:
                FinishIfTarget(OverlayAction.Save);
                return;
            case 'T' when !ctrl:
                FinishIfTarget(OverlayAction.Ocr);
                return;
            case 'P' when !ctrl:
                FinishIfTarget(OverlayAction.Pin);
                return;
            case 'E' when !ctrl:
                FinishIfTarget(OverlayAction.Edit);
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

    private void ClearSelection()
    {
        HasSelection = false;
        Selection = PixelRect.Empty;
    }

    private void SetMode(OverlayMode mode)
    {
        Mode = mode;
        if (mode == OverlayMode.Window) ClearSelection();
        _targetIndex = -1;
        UpdateHover();
        Refresh();
        Announce(AccessibleName());
    }

    /// <summary>Botón o tecla de la barra de modos.</summary>
    private void Run(ModeCommand command)
    {
        switch (command)
        {
            case ModeCommand.Region:
                SetMode(OverlayMode.Region);
                break;
            case ModeCommand.Window:
                SetMode(OverlayMode.Window);
                break;
            case ModeCommand.Timer:
                Finish(OverlayAction.Timer);
                break;
            case ModeCommand.Cancel:
                Finish(OverlayAction.Cancel);
                break;
            default: // un monitor o todos: no queda nada por elegir
                HasSelection = false;
                (HoverWindow, HoverRect) = (null, AreaOf(command));
                Finish(OverlayAction.Confirm);
                break;
        }
    }

    /// <summary>Lo que captura directamente un botón de la barra de modos; vacío si no captura nada.</summary>
    private PixelRect AreaOf(ModeCommand command) => command switch
    {
        ModeCommand.Screen => Snapshot.MonitorAt(Cursor).Monitor.Bounds,
        ModeCommand.AllScreens => Snapshot.VirtualBounds,
        _ => PixelRect.Empty,
    };

    /// <summary>
    /// Tab y Mayús+Tab recorren las ventanas visibles, de la más alta a la más baja, y los monitores.
    /// En modo región quedan como selección ajustable con las flechas; en modo ventana, resaltadas.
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

    // ---------------------------------------------------------------- Lector de pantalla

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
        if (Mode == OverlayMode.Window || QuickHover >= 0 || ModeHover is not null) return IDC.HAND;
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

    // Qué lados mueve cada tirador.
    private static bool MovesLeft(Handle h) => h is Handle.TopLeft or Handle.Left or Handle.BottomLeft;
    private static bool MovesRight(Handle h) => h is Handle.TopRight or Handle.Right or Handle.BottomRight;
    private static bool MovesTop(Handle h) => h is Handle.TopLeft or Handle.Top or Handle.TopRight;
    private static bool MovesBottom(Handle h) => h is Handle.BottomLeft or Handle.Bottom or Handle.BottomRight;

    private static PixelRect Resize(PixelRect r, Handle h, int dx, int dy)
    {
        int l = r.Left, t = r.Top, rr = r.Right, b = r.Bottom;
        if (MovesLeft(h)) l += dx;
        if (MovesRight(h)) rr += dx;
        if (MovesTop(h)) t += dy;
        if (MovesBottom(h)) b += dy;
        var result = PixelRect.FromPoints(new(l, t), new(rr, b));
        return result with { Width = Math.Max(1, result.Width), Height = Math.Max(1, result.Height) };
    }

    private static PixelRect ClampInside(PixelRect r, PixelRect bounds)
    {
        int x = Math.Clamp(r.X, bounds.Left, Math.Max(bounds.Left, bounds.Right - r.Width));
        int y = Math.Clamp(r.Y, bounds.Top, Math.Max(bounds.Top, bounds.Bottom - r.Height));
        return new PixelRect(x, y, Math.Min(r.Width, bounds.Width), Math.Min(r.Height, bounds.Height));
    }

    // ---------------------------------------------------------------- Imán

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
        if (MovesLeft(h)) l = EdgeSnapper.SnapX(l, cy, rects, t);
        if (MovesRight(h)) right = EdgeSnapper.SnapX(right, cy, rects, t);
        if (MovesTop(h)) top = EdgeSnapper.SnapY(cx, top, rects, t);
        if (MovesBottom(h)) b = EdgeSnapper.SnapY(cx, b, rects, t);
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
        if (ModeHover is { } button)
        {
            // Un clic aquí no elige la ventana que hay debajo: se resalta lo que capturaría el botón.
            (HoverWindow, HoverRect) = (null, AreaOf(button.Command));
            return;
        }
        HoverWindow = Snapshot.WindowAt(Cursor);
        HoverRect = HoverWindow is not null
            ? HoverWindow.Bounds.Intersect(Snapshot.VirtualBounds)
            : Snapshot.MonitorAt(Cursor).Monitor.Bounds;
    }

    internal double ScaleAt(PixelPoint p) => Snapshot.MonitorAt(p).Monitor.Scale;

    internal static int HandleSize(double scale) => (int)Math.Round(9 * scale) | 1;

    /// <summary>Grosor del borde de la zona activa, que va por fuera de ella. Con un tema de contraste, más marcado.</summary>
    internal int BorderThickness(double scale) =>
        (HasSelection ? Math.Max(1, (int)Math.Round(scale)) : Math.Max(2, (int)Math.Round(2 * scale))) + (GdiKit.HighContrast ? 2 : 0);

    // ---------------------------------------------------------------- Elementos visuales (coordenadas virtuales)

    internal string LabelText() => $"{Selection.Width} × {Selection.Height}";

    /// <summary>Ancho de una etiqueta con ese texto, a la escala de su monitor.</summary>
    private int LabelWidth(PixelRect monitor, string text) => _windows.First(w => w.Bounds == monitor).LabelWidth(text);

    internal PixelRect LabelRect()
    {
        if (!HasSelection) return PixelRect.Empty;
        var monitor = Snapshot.MonitorAt(Selection.TopLeft).Monitor;
        double s = monitor.Scale;
        int w = LabelWidth(monitor.Bounds, LabelText()), h = (int)(26 * s), gap = (int)(8 * s);
        int y = Selection.Top - h - gap;
        if (y < monitor.Bounds.Top) y = Selection.Top + gap; // sin sitio arriba: dentro de la selección
        int x = Math.Clamp(Selection.Left, monitor.Bounds.Left, monitor.Bounds.Right - w);
        // La esquina puede caer en un hueco entre monitores.
        return new PixelRect(x, Math.Clamp(y, monitor.Bounds.Top, monitor.Bounds.Bottom - h), w, h);
    }

    internal int MagnifierCellSize() => (int)Math.Round(8 * ScaleAt(Cursor));

    internal PixelRect MagnifierRect()
    {
        if (!Options.ShowMagnifier || _drag == DragKind.Move || QuickHover >= 0 || ModeHover is not null) return PixelRect.Empty;
        var monitor = Snapshot.MonitorAt(Cursor).Monitor;
        double s = monitor.Scale;
        int box = MagnifierCells * MagnifierCellSize();
        int infoH = (int)(66 * s); // tres líneas: coordenadas, HEX y RGB
        int w = box, h = box + infoH, off = (int)(24 * s);
        int x = Cursor.X + off, y = Cursor.Y + off;
        if (x + w > monitor.Bounds.Right) x = Cursor.X - off - w;
        if (y + h > monitor.Bounds.Bottom) y = Cursor.Y - off - h;
        return new PixelRect(x, y, w, h);
    }

    // ---------------------------------------------------------------- Barra de modos y barra rápida

    /// <summary>Arriba, en el centro del monitor del cursor. Solo mientras no hay nada elegido: nunca tapa la selección.</summary>
    internal IconBar ModeBar()
    {
        if (!Options.ShowModeBar || HasSelection || IsDragging) return default;
        var monitor = Snapshot.MonitorAt(Cursor).Monitor;
        var bar = IconBar.Measure(ModeButtons.Count, monitor.Scale);
        return bar.At(monitor.Bounds.X + (monitor.Bounds.Width - bar.Bounds.Width) / 2, monitor.Bounds.Y + (int)(20 * monitor.Scale));
    }

    /// <summary>Debajo de la selección, alineada a la derecha; si no cabe, encima; si tampoco, dentro.</summary>
    internal IconBar QuickBar()
    {
        if (!QuickBarVisible) return default;
        var monitor = Snapshot.MonitorAt(new PixelPoint(Selection.Right - 1, Selection.Bottom - 1)).Monitor;
        var bar = IconBar.Measure(QuickButtons.Length, monitor.Scale);
        var (_, _, w, h) = bar.Bounds;
        int gap = (int)Math.Round(8 * monitor.Scale);
        var mb = monitor.Bounds;
        int x = Math.Clamp(Selection.Right - w, mb.Left, mb.Right - w);
        int y = Selection.Bottom + gap;
        if (y + h > mb.Bottom)
        {
            y = Selection.Top - gap - h;
            // Encima está la etiqueta de tamaño: se alinea a la derecha para no pisarla.
            if (y < mb.Top) y = Selection.Bottom - gap - h;
        }
        // La esquina puede caer en un hueco entre monitores.
        return bar.At(x, Math.Clamp(y, mb.Top, mb.Bottom - h));
    }

    /// <summary>Texto de ayuda del botón bajo el cursor, junto a la barra.</summary>
    internal PixelRect QuickTipRect()
    {
        if (QuickHover < 0) return PixelRect.Empty;
        var bar = QuickBar().Bounds;
        double s = ScaleAt(bar.TopLeft);
        var mb = Snapshot.MonitorAt(bar.TopLeft).Monitor.Bounds;
        int w = LabelWidth(mb, QuickButtons[QuickHover].Tip()), h = (int)(26 * s), gap = (int)(6 * s);
        int y = bar.Bottom + gap + h <= mb.Bottom ? bar.Bottom + gap : bar.Top - gap - h;
        return new PixelRect(Math.Clamp(bar.Right - w, mb.Left, mb.Right - w), y, w, h);
    }

    /// <summary>Sobre la barra de modos, qué hace ese botón; si no, qué se puede hacer con el ratón y el teclado.</summary>
    internal string HintText() => ModeHover is { } button ? button.Tip(Options)
        : Mode == OverlayMode.Window ? Strings.HintWindow : HasSelection ? Strings.HintSelected : Strings.HintRegion;

    /// <summary>Arriba; con la barra de modos, justo debajo de ella. Del ancho de su texto.</summary>
    internal PixelRect HintRect()
    {
        if (IsDragging) return PixelRect.Empty;
        var monitor = Snapshot.MonitorAt(Cursor).Monitor;
        double s = monitor.Scale;
        int w = Math.Min(monitor.Bounds.Width - (int)(40 * s), LabelWidth(monitor.Bounds, HintText()) + (int)(8 * s));
        int h = (int)(34 * s);
        var bar = ModeBar().Bounds;
        int y = bar.IsEmpty ? monitor.Bounds.Y + (int)(20 * s) : bar.Bottom + (int)(6 * s);
        return new PixelRect(monitor.Bounds.X + (monitor.Bounds.Width - w) / 2, y, w, h);
    }

    /// <summary>
    /// Lo que se dibuja, siempre en el mismo orden. Lo que se pinte fuera de estas zonas, o cambie sin que
    /// cambie su estado, deja un rastro al mover el ratón.
    /// </summary>
    private Visual[] Visuals()
    {
        // El borde y los tiradores van por fuera, y cada monitor los dibuja a su escala: se cuenta con la mayor.
        double scale = Snapshot.Monitors.Max(m => m.Monitor.Scale);
        var hint = HintRect();
        return
        [
            new(HasSelection ? Selection.Inflate(HandleSize(scale) + 4) : PixelRect.Empty, IsCreating),
            new(LabelRect(), (Selection.Width, Selection.Height)),
            new(HoverRect.IsEmpty ? PixelRect.Empty : HoverRect.Inflate(BorderThickness(scale))),
            new(MagnifierRect(), Cursor),
            new(hint, (HintText(), hint.Contains(Cursor))),
            new(ModeBar().Bounds, (Mode, ModeHover)),
            new(QuickBar().Bounds, QuickHover),
            new(QuickTipRect(), QuickHover),
        ];
    }

    /// <summary>Invalida solo lo que ha cambiado: donde estaba y donde está ahora.</summary>
    private void Refresh()
    {
        if (!IsOpen) return;
        var now = Visuals();
        foreach (var w in _windows)
        {
            var dirty = PixelRect.Empty;
            foreach (var (before, after) in _lastVisual.Zip(now))
            {
                if (before == after) continue;
                if (!before.Rect.IsEmpty) dirty = dirty.Union(before.Rect.Intersect(w.Bounds));
                if (!after.Rect.IsEmpty) dirty = dirty.Union(after.Rect.Intersect(w.Bounds));
            }
            if (!dirty.IsEmpty) w.Invalidate(RECT.From(dirty.Offset(-w.Bounds.X, -w.Bounds.Y)));
        }
        _lastVisual = now;
    }

    // ---------------------------------------------------------------- Cierre

    /// <summary>Las teclas de acción no hacen nada si no hay qué capturar: <see cref="Finish"/> cancelaría.</summary>
    private void FinishIfTarget(OverlayAction action)
    {
        if (HasSelection || !HoverRect.IsEmpty) Finish(action);
    }

    private void Finish(OverlayAction action)
    {
        var region = HasSelection ? Selection : HoverRect;
        if (region.IsEmpty && action != OverlayAction.Timer) action = OverlayAction.Cancel;
        // Sin selección ni ventana, lo resaltado es un monitor completo o todos.
        var kind = HasSelection ? CaptureKind.Region
            : HoverWindow is not null ? CaptureKind.Window
            : Snapshot.Monitors.Count > 1 && region == Snapshot.VirtualBounds ? CaptureKind.AllScreens
            : CaptureKind.Screen;
        var result = new OverlayResult(action, Mode, kind, region, HasSelection ? null : HoverWindow);
        Close();
        Completed?.Invoke(result);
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
