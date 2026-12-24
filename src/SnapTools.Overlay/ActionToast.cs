using SnapTools.Capture;
using SnapTools.Core.Imaging;
using SnapTools.Interop;

namespace SnapTools.Overlay;

/// <summary>
/// Aviso con acciones (QOL-05): miniatura, título, texto y botones (Abrir, Editar, Carpeta…), en la
/// esquina inferior derecha del monitor del cursor. No roba el foco, no sale en las capturas y se
/// cierra solo a los 7 s (se detiene mientras el ratón está encima). Solo hay uno a la vez.
/// </summary>
public sealed unsafe class ActionToast : NativeWindow
{
    public sealed record Action(string Label, System.Action OnClick, bool Primary = false);

    private const int TimerClose = 1;
    private const uint LifetimeMs = 7000;
    private static ActionToast? s_current;

    private readonly string _title, _text;
    private readonly DibBitmap? _thumb;
    private readonly System.Action? _onBody;
    private readonly ButtonStrip _buttons;
    private readonly double _scale;
    private readonly nint _titleFont, _textFont, _buttonFont;
    private bool _hovering;
    private RECT _closeRect;
    private bool _closeHover;

    /// <param name="lifetimeMs">Tiempo hasta cerrarse solo; 0 = queda hasta que el usuario elija (recuperación).</param>
    public static void Show(string title, string text, PixelBuffer? thumbnail, IReadOnlyList<Action> actions, System.Action? onBodyClick = null,
        uint lifetimeMs = LifetimeMs)
    {
        s_current?.Dispose();
        s_current = new ActionToast(title, text, thumbnail, actions, onBodyClick, lifetimeMs);
    }

    public static void CloseCurrent() => s_current?.Dispose();

    private readonly uint _lifetime;

    private ActionToast(string title, string text, PixelBuffer? thumbnail, IReadOnlyList<Action> actions, System.Action? onBodyClick, uint lifetimeMs)
    {
        GdiKit.RefreshColors();
        _lifetime = lifetimeMs;
        _title = title;
        _text = text;
        _onBody = onBodyClick;
        _buttons = new ButtonStrip(actions.Select(a => new ButtonStrip.Item(a.Label, a.OnClick, a.Primary)));

        var monitor = Monitors.FromPoint(Monitors.GetAll(), Monitors.CursorPosition());
        _scale = monitor.Scale;
        _titleFont = GdiKit.Font(_scale, 14, bold: true);
        _textFont = GdiKit.Font(_scale, 12);
        _buttonFont = GdiKit.Font(_scale, 12);

        if (thumbnail is not null)
        {
            int tw = Px(96), th = Px(64);
            double k = Math.Min(1, Math.Min((double)tw / thumbnail.Width, (double)th / thumbnail.Height));
            var small = k < 1 ? ImageOps.Resize(thumbnail, Math.Max(1, (int)(thumbnail.Width * k)), Math.Max(1, (int)(thumbnail.Height * k))) : thumbnail;
            _thumb = DibBitmap.FromPixelBuffer(small);
        }

        int width = Px(380), height = Px(actions.Count > 0 ? 124 : 84);
        var wa = monitor.WorkArea;
        int margin = Px(12);
        CreateHandle("SnapTools.Toast", WS_EX.TOPMOST | WS_EX.TOOLWINDOW | WS_EX.NOACTIVATE, WS.POPUP,
            wa.Right - width - margin, wa.Bottom - height - margin, width, height);
        User32.SetWindowRgn(Handle, Gdi32.CreateRoundRectRgn(0, 0, width + 1, height + 1, Px(16), Px(16)), true);
        User32.SetWindowDisplayAffinity(Handle, WDA.EXCLUDEFROMCAPTURE);
        SetAccessibleName(title);
        User32.SetWindowPos(Handle, HWND_.TOPMOST, 0, 0, 0, 0, SWP.NOMOVE | SWP.NOSIZE | SWP.NOACTIVATE | SWP.SHOWWINDOW);
        Accessibility.Announce(Handle, $"{title}. {text}"); // no recibe el foco: hay que decirlo
        if (_lifetime > 0) User32.SetTimer(Handle, TimerClose, _lifetime, 0);
    }

    private int Px(double dip) => (int)Math.Round(dip * _scale);

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case WM.MOUSEACTIVATE:
                handled = true;
                return MA.NOACTIVATE;
            case WM.PAINT:
                handled = true;
                GdiKit.DoubleBuffered(Handle, Paint);
                return 0;
            case WM.PRINTCLIENT:
                handled = true;
                User32.GetClientRect(Handle, out var client);
                Paint(wParam, client);
                return 0;
            case WM.ERASEBKGND:
                handled = true;
                return 1;
            case WM.MOUSEMOVE:
            {
                handled = true;
                if (!_hovering)
                {
                    _hovering = true;
                    User32.KillTimer(Handle, TimerClose);
                    GdiKit.TrackLeave(Handle);
                }
                int x = LoWord(lParam), y = HiWord(lParam);
                bool closeHover = _closeRect.Contains(x, y);
                if (_buttons.SetHover(_buttons.HitTest(x, y)) | closeHover != _closeHover)
                {
                    _closeHover = closeHover;
                    Invalidate();
                }
                return 0;
            }
            case WM.MOUSELEAVE:
                handled = true;
                _hovering = false;
                _closeHover = false;
                _buttons.SetHover(-1);
                Invalidate();
                if (_lifetime > 0) User32.SetTimer(Handle, TimerClose, 3000, 0);
                return 0;
            case WM.LBUTTONUP:
            {
                handled = true;
                int x = LoWord(lParam), y = HiWord(lParam);
                if (_closeRect.Contains(x, y))
                {
                    Dispose();
                    return 0;
                }
                int i = _buttons.HitTest(x, y);
                var action = i >= 0 ? _buttons.Items[i].OnClick : _onBody;
                Dispose();
                action?.Invoke();
                return 0;
            }
            case WM.TIMER when wParam == TimerClose:
                handled = true;
                Dispose();
                return 0;
        }
        return 0;
    }

    private void Paint(nint hdc, RECT rc)
    {
        var colors = GdiKit.Colors;
        GdiKit.Fill(hdc, rc, colors.Background);
        GdiKit.FillRound(hdc, new RECT(0, 0, rc.Right, rc.Bottom), Px(8), colors.Background, colors.Border);

        int pad = Px(14);
        int left = pad;
        if (_thumb is not null)
        {
            int boxW = Px(96), boxH = Px(64);
            int tx = pad + (boxW - _thumb.Width) / 2, ty = pad + (boxH - _thumb.Height) / 2;
            using (var src = new MemoryDC(_thumb.HBitmap, hdc))
            {
                Gdi32.BitBlt(hdc, tx, ty, _thumb.Width, _thumb.Height, src.Hdc, 0, 0, GDI.SRCCOPY);
            }
            GdiKit.Frame(hdc, new RECT(tx - 1, ty - 1, tx + _thumb.Width + 1, ty + _thumb.Height + 1), colors.Border);
            left += boxW + Px(12);
        }

        _closeRect = new RECT(rc.Right - Px(36), Px(6), rc.Right - Px(6), Px(36));
        if (_closeHover) GdiKit.FillRound(hdc, _closeRect, Px(4), colors.Hover);
        GdiKit.Text(hdc, "✕", _closeRect, _textFont, _closeHover ? colors.HoverText : colors.TextDim, GDI.DT_CENTER | GDI.DT_VCENTER | GDI.DT_SINGLELINE);

        var titleRect = new RECT(left, pad - Px(2), rc.Right - Px(40), pad + Px(22));
        GdiKit.Text(hdc, _title, titleRect, _titleFont, colors.Text, GDI.DT_LEFT | GDI.DT_SINGLELINE | DT_END_ELLIPSIS);
        var textRect = new RECT(left, pad + Px(24), rc.Right - pad, pad + Px(64));
        GdiKit.Text(hdc, _text, textRect, _textFont, colors.TextDim, GDI.DT_LEFT | DT_WORDBREAK | DT_PATH_ELLIPSIS | DT_EDITCONTROL);

        if (_buttons.Items.Count == 0) return;
        var area = new RECT(pad, rc.Bottom - pad - Px(30), rc.Right - pad, rc.Bottom - pad);
        int used = _buttons.Layout(hdc, area, _buttonFont, Px(14), Px(8));
        _buttons.Offset(area.Width - used); // alineados a la derecha
        _buttons.Paint(hdc, _buttonFont, Px(4));
    }

    private const uint DT_WORDBREAK = 0x10, DT_PATH_ELLIPSIS = 0x4000, DT_END_ELLIPSIS = 0x8000, DT_EDITCONTROL = 0x2000;

    protected override void OnDestroyed()
    {
        if (ReferenceEquals(s_current, this)) s_current = null;
        _thumb?.Dispose();
        Gdi32.DeleteObject(_titleFont);
        Gdi32.DeleteObject(_textFont);
        Gdi32.DeleteObject(_buttonFont);
    }
}
