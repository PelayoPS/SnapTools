using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.History;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Editor;
using SnapTools.Interop;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.History;
using Windows.Foundation;
using Windows.System;
using static SnapTools.Editor.UiKit;

namespace SnapTools.App;

/// <summary>
/// Historial de capturas: miniaturas con búsqueda por app, título o fecha. Clic o
/// Intro = abrir en el editor; clic derecho o la tecla Menú = copiar, mostrar en la carpeta o
/// eliminar. Proceso de UI propio (<c>--history</c>, una sola instancia). Solo controles verificados
/// con AOT.
/// </summary>
public sealed partial class HistoryWindow : Window
{
    /// <summary>A cuánto de la parte visible se carga una miniatura: unas tres filas, para no ver huecos al desplazarse.</summary>
    private const double ThumbLoadDistance = 720;

    private readonly HistoryStore _store;
    private readonly ClipboardService _clipboard = new();
    // Con el teclado, la cuadrícula es una sola parada de Tab y se recorre con las flechas.
    private readonly WrapPanel _grid = new()
    {
        ItemWidth = 256,
        ItemHeight = 236,
        Spacing = 16,
        TabFocusNavigation = KeyboardNavigationMode.Once,
        XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
    };
    private readonly TextBox _search;
    private readonly TextBlock _summary = new() { Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _empty = new() { Text = Strings.HistoryEmpty, Opacity = 0.7, FontSize = 16, TextAlignment = TextAlignment.Center };
    private readonly StackPanel _emptyPanel = new() { Spacing = 16, Margin = new Thickness(0, 140, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Dictionary<string, Button> _cards = []; // se reutilizan al filtrar: cada una decodifica su miniatura
    private List<HistoryEntry> _entries = [];
    private DateTime _folderTime;
    private (string? Id, long Time) _lastOpened;

    public HistoryWindow(HistoryStore store, AppSettings settings)
    {
        _store = store;
        Title = Strings.HistoryTitle;
        SystemBackdrop = new MicaBackdrop();

        var root = new Grid().Rows(GridLength.Auto, GridLength.Auto, Star);
        root.Children.Add(TitleBar(this, new TextBlock { Text = Strings.HistoryTitle }));
        var top = new Grid { ColumnSpacing = 12, Padding = new Thickness(24, 4, 24, 12) }.Columns(Star, GridLength.Auto, GridLength.Auto);
        _search = new TextBox { PlaceholderText = Strings.HistorySearch, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 }.Named(Strings.HistorySearch);
        _search.TextChanged += (_, _) =>
        {
            ApplyFilter();
            Announce(_summary, _summary.Text);
        };
        top.Children.Add(_search);
        Grid.SetColumn(_summary, 1);
        top.Children.Add(_summary);
        var clear = new Button { Content = Strings.HistoryClear };
        clear.Click += (_, _) => ConfirmClear(clear);
        AutomationProperties.SetHelpText(clear, Strings.HistoryClearConfirm);
        Grid.SetColumn(clear, 2);
        top.Children.Add(clear);
        Grid.SetRow(top, 1);
        root.Children.Add(top);

        var emptyIcon = Icon("\uE81C", 44);
        emptyIcon.Opacity = 0.35;
        _emptyPanel.Children.Add(emptyIcon);
        _emptyPanel.Children.Add(_empty);
        var content = new StackPanel();
        content.Children.Add(_emptyPanel);
        content.Children.Add(_grid);
        var scroll = VerticalScroller(content);
        scroll.Padding = new Thickness(24, 4, 24, 24);
        Grid.SetRow(scroll, 2);
        root.Children.Add(scroll);
        Content = root;

        ApplyTheme(this, root, settings.Theme);
        Closed += (_, _) => _clipboard.Dispose();
        Reload();
        // Al volver a la ventana puede haber capturas nuevas.
        Activated += (_, e) =>
        {
            if (e.WindowActivationState != WindowActivationState.Deactivated && FolderTime() != _folderTime) Reload();
        };
    }

    /// <summary>Cambia al añadir o borrar capturas: comprobarlo es mucho más barato que leer la lista.</summary>
    private DateTime FolderTime() => Directory.GetLastWriteTimeUtc(_store.Folder);

    private void Reload()
    {
        _folderTime = FolderTime();
        try
        {
            _entries = _store.List();
        }
        catch (Exception ex)
        {
            Log.Error("Historial: no se pudo leer", ex);
            _entries = [];
        }
        foreach (var gone in _cards.Keys.Except(_entries.Select(e => e.Id)).ToList()) _cards.Remove(gone);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = _search.Text;
        var visible = _entries.Where(e => e.Matches(query)).ToList();
        _grid.Children.Clear();
        foreach (var entry in visible)
        {
            if (!_cards.TryGetValue(entry.Id, out var card)) _cards[entry.Id] = card = Card(entry);
            _grid.Children.Add(card);
        }
        _empty.Text = _entries.Count == 0 ? Strings.HistoryEmpty : Strings.HistoryNoMatches;
        _emptyPanel.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        long bytes = _entries.Sum(e => e.Bytes);
        _summary.Text = _entries.Count == 0 ? ""
            : visible.Count < _entries.Count ? Strings.HistoryFiltered(visible.Count, _entries.Count)
            : Strings.HistoryCount(_entries.Count, bytes < 1024 * 1024 ? $"{Math.Max(1, bytes / 1024)} KB" : $"{bytes / (1024.0 * 1024):0.#} MB");
    }

    /// <summary>Mensaje en el sitio del resumen, que vuelve al filtrar o al cambiar el historial.</summary>
    private void ShowMessage(string text)
    {
        _summary.Text = text;
        Announce(_summary, text);
    }

    private Button Card(HistoryEntry entry)
    {
        var image = new Image { Stretch = Stretch.Uniform, Margin = new Thickness(6) };
        // Solo tienen imagen las que se ven o están cerca: con un historial largo, todas gastarían mucha memoria.
        image.EffectiveViewportChanged += (_, e) =>
        {
            bool near = e.BringIntoViewDistanceY < ThumbLoadDistance;
            if (near == image.Source is not null) return;
            image.Source = near ? Thumbnail(entry.Id) : null;
        };

        var caption = new TextBlock { Text = entry.Caption, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var details = new TextBlock
        {
            Text = $"{entry.Timestamp:g} · {entry.Width} × {entry.Height}",
            Opacity = 0.7,
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var preview = Well(image, radius: 4);
        preview.Height = 164;
        preview.Margin = new Thickness(0, 0, 0, 6);
        details.Margin = caption.Margin = new Thickness(4, 0, 4, 0);
        var panel = new StackPanel { Spacing = 2 };
        panel.Children.Add(preview);
        panel.Children.Add(caption);
        panel.Children.Add(details);

        var card = new Button
        {
            Content = panel,
            Padding = new Thickness(8),
            CornerRadius = new CornerRadius(8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Top,
        }.Named($"{entry.Caption}, {details.Text}");
        ToolTipService.SetToolTip(card, string.Join(Environment.NewLine, new[] { entry.AppName, entry.WindowTitle }.Where(t => !string.IsNullOrWhiteSpace(t))));
        card.Click += (_, _) => Open(entry);
        card.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Delete) Delete(entry);
            else if (e.Key == VirtualKey.C && IsDown(VirtualKey.Control)) _ = CopyAsync(entry);
            else return;
            e.Handled = true;
        };

        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem(Strings.HistoryOpen, "\uE70F", () => Open(entry)));
        menu.Items.Add(MenuItem(Strings.HistoryCopy, "\uE8C8", () => _ = CopyAsync(entry)));
        menu.Items.Add(MenuItem(Strings.HistoryShowFile, "\uE838", () => ShellDialogs.ShowInFolder(_store.ImagePath(entry.Id))));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Strings.HistoryDelete, "\uE74D", () => Delete(entry)));
        card.ContextFlyout = menu;
        return card;
    }

    private BitmapImage? Thumbnail(string id)
    {
        try
        {
            return new BitmapImage(new Uri(_store.ThumbPath(id))) { DecodePixelWidth = HistoryStore.ThumbWidth };
        }
        catch (Exception ex)
        {
            Log.Warn($"Historial: miniatura ilegible: {ex.Message}");
            return null;
        }
    }

    /// <summary>Basta un clic: el segundo de un doble clic no abre otro editor.</summary>
    private void Open(HistoryEntry entry)
    {
        long now = Environment.TickCount64;
        bool doubleClick = entry.Id == _lastOpened.Id && now - _lastOpened.Time <= User32.GetDoubleClickTime();
        _lastOpened = (entry.Id, now);
        if (!doubleClick) UiProcess.Start(UiProcess.Open, _store.ImagePath(entry.Id));
    }

    private async Task CopyAsync(HistoryEntry entry)
    {
        try
        {
            var image = await ImageDecoder.DecodeFileAsync(_store.ImagePath(entry.Id));
            ShowMessage(_clipboard.SetImage(image) ? Strings.CopiedToClipboard : Strings.CopyFailed);
        }
        catch (Exception ex)
        {
            Log.Error("Historial: no se pudo copiar", ex);
        }
    }

    private void Delete(HistoryEntry entry)
    {
        int index = _cards.TryGetValue(entry.Id, out var card) ? _grid.Children.IndexOf(card) : -1;
        if (!_store.Delete(entry.Id))
        {
            ShowMessage(Strings.HistoryDeleteFailed);
            return;
        }
        _folderTime = FolderTime();
        _entries.Remove(entry);
        _cards.Remove(entry.Id);
        ApplyFilter();
        Announce(_summary, Strings.ObjectDeleted);
        // El foco pasa a la captura que ocupa su lugar: así se pueden borrar varias seguidas con Supr.
        if (index < 0) return;
        if (_grid.Children.Count == 0) _search.Focus(FocusState.Programmatic);
        else ((Control)_grid.Children[Math.Min(index, _grid.Children.Count - 1)]).Focus(FocusState.Programmatic);
    }

    /// <summary>Confirmación en un Flyout (ContentDialog no está verificado con AOT).</summary>
    private void ConfirmClear(FrameworkElement anchor)
    {
        var flyout = new Flyout();
        var yes = TextButton(Strings.HistoryClear, () =>
        {
            flyout.Hide();
            _store.Clear();
            Reload();
        });
        var panel = new StackPanel { Spacing = 12, MaxWidth = 300 };
        panel.Children.Add(new TextBlock { Text = Strings.HistoryClearConfirm, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(yes);
        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }
}

/// <summary>
/// Panel que coloca hijos de tamaño fijo en filas (WinUI 3 no trae WrapPanel y GridView necesita
/// plantillas y enlaces, que se evitan con AOT).
/// </summary>
public sealed partial class WrapPanel : Panel
{
    public double ItemWidth { get; set; } = 200;

    public double ItemHeight { get; set; } = 200;

    public double Spacing { get; set; } = 8;

    protected override Size MeasureOverride(Size availableSize)
    {
        var item = new Size(ItemWidth, ItemHeight);
        foreach (var child in Children) child.Measure(item);
        int columns = Columns(availableSize.Width);
        int rows = (Children.Count + columns - 1) / columns;
        double width = double.IsInfinity(availableSize.Width) ? columns * (ItemWidth + Spacing) : availableSize.Width;
        return new Size(width, Math.Max(0, rows * (ItemHeight + Spacing) - Spacing));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        int columns = Columns(finalSize.Width);
        for (int i = 0; i < Children.Count; i++)
        {
            int row = i / columns, col = i % columns;
            Children[i].Arrange(new Rect(col * (ItemWidth + Spacing), row * (ItemHeight + Spacing), ItemWidth, ItemHeight));
        }
        return finalSize;
    }

    private int Columns(double width) =>
        double.IsInfinity(width) ? Math.Max(1, Children.Count) : Math.Max(1, (int)((width + Spacing) / (ItemWidth + Spacing)));
}
