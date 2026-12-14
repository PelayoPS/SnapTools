using SnapTools.Core.Diagnostics;
using SnapTools.Interop;

namespace SnapTools.Services.Tray;

/// <summary>Entrada del menú contextual de la bandeja. Text null = separador.</summary>
public sealed record TrayMenuItem(string? Text, Action? OnClick = null, bool Enabled = true, bool Checked = false)
{
    public static TrayMenuItem Separator { get; } = new(Text: null);
}

/// <summary>
/// Icono en el área de notificación (QOL-01) con menú Win32 nativo, que abre al instante.
/// Usa una ventana oculta de nivel superior (no "message-only") para recibir el mensaje
/// "TaskbarCreated" y volver a añadir el icono si el Explorador se reinicia.
/// </summary>
public sealed unsafe class TrayIcon : NativeWindow
{
    private const uint CallbackMessage = WM.APP + 1;
    private const uint NOTIFYICON_VERSION_4 = 4;
    private const uint WM_CONTEXTMENU = 0x007B;
    private const uint NIN_SELECT = WM.USER;
    private const uint NIN_KEYSELECT = WM.USER + 1;

    private readonly uint _taskbarCreated;
    private nint _icon;
    private string _tooltip;
    private bool _added;

    public Func<IReadOnlyList<TrayMenuItem>>? MenuProvider { get; set; }

    public event Action? Activated;

    public TrayIcon(nint icon, string tooltip)
    {
        _icon = icon;
        _tooltip = tooltip;
        CreateHandle("SnapTools.Tray", WS_EX.TOOLWINDOW, WS.POPUP, 0, 0, 0, 0);
        _taskbarCreated = User32.RegisterWindowMessageW("TaskbarCreated");
        Add();
    }

    public void SetTooltip(string tooltip)
    {
        _tooltip = tooltip;
        if (_added) Notify(NIM.MODIFY);
    }

    public void SetIcon(nint icon)
    {
        _icon = icon;
        if (_added) Notify(NIM.MODIFY);
    }

    private void Add()
    {
        _added = Notify(NIM.ADD);
        if (_added)
        {
            var data = CreateData();
            data.uVersion = NOTIFYICON_VERSION_4;
            Shell32.Shell_NotifyIconW(NIM.SETVERSION, &data);
        }
        else
        {
            Log.Warn("No se pudo añadir el icono de la bandeja.");
        }
    }

    private bool Notify(uint message)
    {
        var data = CreateData();
        return Shell32.Shell_NotifyIconW(message, &data);
    }

    private NOTIFYICONDATAW CreateData()
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = Handle,
            uID = 1,
            uFlags = NIF.MESSAGE | NIF.ICON | NIF.TIP | NIF.SHOWTIP,
            uCallbackMessage = CallbackMessage,
            hIcon = _icon,
        };
        var tip = _tooltip.AsSpan(0, Math.Min(_tooltip.Length, 127));
        tip.CopyTo(new Span<char>(data.szTip, 128));
        return data;
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == CallbackMessage)
        {
            uint evt = (uint)LoWord(lParam) & 0xFFFF;
            switch (evt)
            {
                case NIN_SELECT:
                case NIN_KEYSELECT:
                    Activated?.Invoke();
                    break;
                case WM_CONTEXTMENU:
                    ShowMenu(LoWord(wParam), HiWord(wParam));
                    break;
            }
            handled = true;
            return 0;
        }
        if (msg == _taskbarCreated && _taskbarCreated != 0)
        {
            Add();
            handled = true;
        }
        return 0;
    }

    private void ShowMenu(int x, int y)
    {
        var items = MenuProvider?.Invoke();
        if (items is null || items.Count == 0) return;

        var menu = User32.CreatePopupMenu();
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                if (item.Text is null)
                {
                    User32.AppendMenuW(menu, MF.SEPARATOR, 0, null);
                    continue;
                }
                uint flags = MF.STRING | (item.Enabled ? 0 : MF.GRAYED) | (item.Checked ? MF.CHECKED : 0);
                User32.AppendMenuW(menu, flags, (nuint)(i + 1), item.Text);
            }

            // Necesario para que el menú se cierre al hacer clic fuera (documentado en TrackPopupMenu).
            User32.SetForegroundWindow(Handle);
            int cmd = User32.TrackPopupMenuEx(menu, TPM.RIGHTBUTTON | TPM.RETURNCMD | TPM.BOTTOMALIGN, x, y, Handle, 0);
            User32.PostMessageW(Handle, 0, 0, 0);
            if (cmd > 0) items[cmd - 1].OnClick?.Invoke();
        }
        finally
        {
            User32.DestroyMenu(menu);
        }
    }

    public override void Dispose()
    {
        if (_added && IsCreated)
        {
            Notify(NIM.DELETE);
            _added = false;
        }
        base.Dispose();
    }
}
