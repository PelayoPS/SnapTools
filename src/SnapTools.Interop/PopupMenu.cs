namespace SnapTools.Interop;

/// <summary>Entrada de un menú emergente. Text null = separador.</summary>
public sealed record PopupMenuItem(string? Text, Action? OnClick = null, bool Enabled = true, bool Checked = false,
    IReadOnlyList<PopupMenuItem>? Children = null)
{
    public static PopupMenuItem Separator { get; } = new(Text: null);
}

/// <summary>Menú Win32 nativo, que abre al instante: el de la bandeja y el de las imágenes fijadas.</summary>
public static unsafe class PopupMenu
{
    /// <summary>Muestra el menú y espera. Devuelve la acción elegida, con el menú ya cerrado, o null.</summary>
    /// <param name="flags">Opciones de colocación (<see cref="TPM"/>).</param>
    public static Action? Show(nint owner, IReadOnlyList<PopupMenuItem> items, int x, int y, uint flags = 0)
    {
        var commands = new List<PopupMenuItem>();
        var menu = Build(items, commands);
        try
        {
            // Necesario para que el menú se cierre al hacer clic fuera (documentado en TrackPopupMenu).
            User32.SetForegroundWindow(owner);
            int cmd = User32.TrackPopupMenuEx(menu, TPM.RIGHTBUTTON | TPM.RETURNCMD | flags, x, y, owner, 0);
            return cmd > 0 ? commands[cmd - 1].OnClick : null;
        }
        finally
        {
            User32.DestroyMenu(menu); // destruye también los submenús
        }
    }

    private static nint Build(IReadOnlyList<PopupMenuItem> items, List<PopupMenuItem> commands)
    {
        var menu = User32.CreatePopupMenu();
        foreach (var item in items)
        {
            if (item.Text is null)
            {
                User32.AppendMenuW(menu, MF.SEPARATOR, 0, null);
                continue;
            }
            uint flags = MF.STRING | (item.Enabled ? 0 : MF.GRAYED) | (item.Checked ? MF.CHECKED : 0);
            if (item.Children is { Count: > 0 })
            {
                var sub = Build(item.Children, commands);
                User32.AppendMenuW(menu, flags | MF.POPUP, (nuint)sub, item.Text);
                continue;
            }
            commands.Add(item);
            User32.AppendMenuW(menu, flags, (nuint)commands.Count, item.Text);
        }
        return menu;
    }
}
