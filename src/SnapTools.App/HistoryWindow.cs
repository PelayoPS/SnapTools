using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.History;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Interop;
using SnapTools.Services.Clipboard;
using SnapTools.Services.Export;
using SnapTools.Services.History;
using Windows.Foundation;
using Windows.Graphics;

namespace SnapTools.App;

/// <summary>
/// Historial de capturas (QOL-06, T4.1): miniaturas con búsqueda por app, título o fecha. Clic =
/// abrir en el editor; clic derecho = copiar, mostrar en la carpeta o eliminar. Proceso de UI propio
/// (<c>--history</c>, una sola instancia). Solo controles verificados con AOT (ADR-014).
/// </summary>
public sealed partial class HistoryWindow : Window
{
    private readonly HistoryStore _store;
    private readonly AppSettings _settings;
    private readonly ClipboardService _clipboard = new();
    private readonly WrapPanel _grid = new() { ItemWidth = 256, ItemHeight = 228, Spacing = 12 };
    private readonly TextBox _search;
    private readonly TextBlock _summary = new() { Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _empty = new() { Text = Strings.HistoryEmpty, Opacity = 0.6, FontSize = 16, Margin = new Thickness(4, 24, 0, 0), Visibility = Visibility.Collapsed };
    private List<HistoryEntry> _entries = [];

    public HistoryWindow(HistoryStore store, AppSettings settings)
    {
        _store = store;
        _settings = settings;
        Title = Strings.HistoryTitle;
        SystemBackdrop = new MicaBackdrop();

        var root = new Grid { Padding = new Thickness(20, 16, 20, 0), RowSpacing = 12 };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var top = new Grid { ColumnSpacing = 12 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _search = new TextBox { PlaceholderText = Strings.HistorySearch, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 260 };
        _search.TextChanged += (_, _) => ApplyFilter();
        top.Children.Add(_search);
        Grid.SetColumn(_summary, 1);
        top.Children.Add(_summary);
        var clear = new Button { Content = Strings.HistoryClear };
        clear.Click += (_, _) => ConfirmClear(clear);
        Grid.SetColumn(clear, 2);
        top.Children.Add(clear);
        root.Children.Add(top);

        var content = new StackPanel();
        content.Children.Add(_empty);
        content.Children.Add(_grid);
        var scroll = new ScrollViewer { Content = content, Padding = new Thickness(0, 0, 0, 20) };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        Content = root;

        root.RequestedTheme = settings.Theme switch { "light" => ElementTheme.Light, "dark" => ElementTheme.Dark, _ => ElementTheme.Default };
        Closed += (_, _) => _clipboard.Dispose();
        Reload();
    }

    public void Place(RectInt32 workArea, double scale)
    {
        int w = (int)Math.Min(1180 * scale, workArea.Width * 0.9), h = (int)Math.Min(820 * scale, workArea.Height * 0.9);
        AppWindow.MoveAndResize(new RectInt32(workArea.X + (workArea.Width - w) / 2, workArea.Y + (workArea.Height - h) / 2, w, h));
    }

    private void Reload()
    {
        try
        {
            _entries = _store.List();
        }
        catch (Exception ex)
        {
            Log.Error("Historial: no se pudo leer", ex);
            _entries = [];
        }
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var query = _search.Text;
        var visible = _entries.Where(e => e.Matches(query)).ToList();
        _grid.Children.Clear();
        foreach (var entry in visible) _grid.Children.Add(Card(entry));
        _empty.Text = _entries.Count == 0 ? Strings.HistoryEmpty : Strings.HistoryNoMatches;
        _empty.Visibility = visible.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        long bytes = _entries.Sum(e => e.Bytes);
        _summary.Text = Strings.HistoryCount(_entries.Count, bytes < 1024 * 1024 ? $"{Math.Max(1, bytes / 1024)} KB" : $"{bytes / (1024.0 * 1024):0.#} MB");
    }

    private Border Card(HistoryEntry entry)
    {
        var image = new Image { Stretch = Stretch.Uniform, Height = 160 };
        try
        {
            image.Source = new BitmapImage(new Uri(_store.ThumbPath(entry.Id))) { DecodePixelWidth = HistoryStore.ThumbWidth };
        }
        catch (Exception ex)
        {
            Log.Warn($"Historial: miniatura ilegible: {ex.Message}");
        }

        var caption = new TextBlock { Text = entry.Caption, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var details = new TextBlock
        {
            Text = $"{entry.Timestamp:g} · {entry.Width} × {entry.Height}",
            Opacity = 0.7,
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(image);
        panel.Children.Add(caption);
        panel.Children.Add(details);

        var idle = new SolidColorBrush(Windows.UI.Color.FromArgb(0x18, 0x80, 0x80, 0x80));
        var hover = new SolidColorBrush(Windows.UI.Color.FromArgb(0x38, 0x80, 0x80, 0x80));
        var card = new Border { Child = panel, Padding = new Thickness(8), CornerRadius = new CornerRadius(8), Background = idle };
        ToolTipService.SetToolTip(card, string.Join(Environment.NewLine, new[] { entry.AppName, entry.WindowTitle }.Where(t => !string.IsNullOrWhiteSpace(t))));
        card.PointerEntered += (_, _) => card.Background = hover;
        card.PointerExited += (_, _) => card.Background = idle;
        card.Tapped += (_, _) => Open(entry);

        var menu = new MenuFlyout();
        menu.Items.Add(Item(Strings.HistoryOpen, "", () => Open(entry)));
        menu.Items.Add(Item(Strings.HistoryCopy, "", () => _ = CopyAsync(entry)));
        menu.Items.Add(Item(Strings.HistoryShowFile, "", () => ShellDialogs.ShowInFolder(_store.ImagePath(entry.Id))));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(Item(Strings.HistoryDelete, "", () => Delete(entry)));
        card.ContextFlyout = menu;
        return card;
    }

    private static MenuFlyoutItem Item(string text, string glyph, Action onClick)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => onClick();
        return item;
    }

    private void Open(HistoryEntry entry) => EditorHost.StartUiProcess("--open", _store.ImagePath(entry.Id));

    private async Task CopyAsync(HistoryEntry entry)
    {
        try
        {
            var image = await ImageDecoder.DecodeFileAsync(_store.ImagePath(entry.Id));
            _clipboard.SetImage(image);
        }
        catch (Exception ex)
        {
            Log.Error("Historial: no se pudo copiar", ex);
        }
    }

    private void Delete(HistoryEntry entry)
    {
        _store.Delete(entry.Id);
        _entries.Remove(entry);
        ApplyFilter();
    }

    /// <summary>Confirmación en un Flyout (ContentDialog no está verificado con AOT).</summary>
    private void ConfirmClear(FrameworkElement anchor)
    {
        var flyout = new Flyout();
        var yes = new Button { Content = Strings.HistoryClear };
        yes.Click += (_, _) =>
        {
            flyout.Hide();
            _store.Clear();
            Reload();
        };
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
