using System.Diagnostics;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Effects;
using Windows.Graphics;
using Windows.System;

namespace SnapTools.Editor;

/// <summary>
/// Ventana del editor (T2.3): barra de herramientas, barra de propiedades contextual, lienzo y
/// barra de estado sobre fondo Mica. La interfaz se construye en código (ADR-014): sin XAML ni
/// bindings por reflexión, compatible con Native AOT.
/// </summary>
public sealed partial class EditorWindow : Window
{
    private static readonly (ToolKind Kind, string Glyph, Func<string> Tip, VirtualKey Key)[] ToolDefs =
    [
        (ToolKind.Select, "", () => Strings.ToolSelect, VirtualKey.V),
        (ToolKind.Arrow, "", () => Strings.ToolArrow, VirtualKey.A),
        (ToolKind.Line, "", () => Strings.ToolLine, VirtualKey.L),
        (ToolKind.Rectangle, "", () => Strings.ToolRectangle, VirtualKey.R),
        (ToolKind.Ellipse, "", () => Strings.ToolEllipse, VirtualKey.E),
        (ToolKind.Pen, "", () => Strings.ToolPen, VirtualKey.P),
        (ToolKind.Highlighter, "", () => Strings.ToolHighlighter, VirtualKey.H),
        (ToolKind.Text, "", () => Strings.ToolText, VirtualKey.T),
        (ToolKind.Redact, "\uE72E", () => Strings.ToolRedact, VirtualKey.B),
        (ToolKind.Counter, "", () => Strings.ToolCounter, VirtualKey.N),
        (ToolKind.Spotlight, "\uE706", () => Strings.ToolSpotlight, VirtualKey.F),
        (ToolKind.Eraser, "", () => Strings.ToolEraser, VirtualKey.X),
        (ToolKind.Crop, "", () => Strings.ToolCrop, VirtualKey.C),
        (ToolKind.Eyedropper, "", () => Strings.ToolEyedropper, VirtualKey.I),
    ];

    private static readonly string[] Fonts =
    [
        "Segoe UI", "Segoe UI Variable Display", "Arial", "Calibri", "Cambria", "Cascadia Code", "Consolas",
        "Comic Sans MS", "Georgia", "Impact", "Times New Roman", "Verdana",
    ];

    private readonly EditorDocument _document;
    private readonly IEditorHost _host;
    private readonly EditorCanvas _canvas;
    private readonly Grid _root;
    private readonly StackPanel _properties;
    private readonly Dictionary<ToolKind, ToggleButton> _toolButtons = [];
    private readonly Button _undo, _redo, _zoomLabel;
    private readonly TextBlock _status, _cursorText, _sizeText;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _statusTimer;
    private Action<ArgbColor>? _eyedropperTarget;
    private bool _updatingCropFields;
    private NumberInput? _cropWidth, _cropHeight;
    private readonly StackPanel _savedActions;
    private readonly ToggleButton _frameButton;
    private string? _lastSavedPath;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _recoveryTimer;
    private int _recoveryVersion;

    public event Action? FirstDraw;

    public EditorWindow(EditorDocument document, IEditorHost host)
    {
        _document = document;
        _host = host;
        Title = $"{Strings.EditorTitle} · {document.BaseImage.Width} × {document.BaseImage.Height}";
        SystemBackdrop = new MicaBackdrop();

        var editor = host.Settings.Editor;
        _canvas = new EditorCanvas(document, kind => editor.StyleFor(kind));

        _root = new Grid();
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // --- Barra de herramientas
        var toolbar = new Grid { Padding = new Thickness(8, 6, 8, 2), ColumnSpacing = 8 };
        // Las herramientas ocupan el espacio libre y se desplazan si no caben: Guardar/Copiar/Más siempre visibles.
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var (kind, glyph, tip, _) in ToolDefs)
        {
            var button = new ToggleButton { Content = kind == ToolKind.Counter ? CounterIcon() : Icon(glyph), Padding = new Thickness(9, 7, 9, 7) };
            Tip(button, tip());
            button.Click += (_, _) =>
            {
                if (kind == ToolKind.Eyedropper) _eyedropperTarget = null;
                _canvas.SetTool(kind);
                _canvas.FocusCanvas();
            };
            _toolButtons[kind] = button;
            tools.Children.Add(button);
            if (kind is ToolKind.Select or ToolKind.Ellipse or ToolKind.Text) tools.Children.Add(Separator());
        }

        _undo = IconButton("", Strings.Undo, () => _document.History.Undo());
        _redo = IconButton("", Strings.Redo, () => _document.History.Redo());
        tools.Children.Add(Separator());
        tools.Children.Add(_undo);
        tools.Children.Add(_redo);
        toolbar.Children.Add(new ScrollViewer
        {
            Content = tools,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
        });

        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        right.Children.Add(IconButton("", Strings.ZoomOut, () => _canvas.ZoomStep(-1)));
        _zoomLabel = new Button { MinWidth = 64, Padding = new Thickness(6, 5, 6, 5) };
        Tip(_zoomLabel, Strings.ZoomActual);
        _zoomLabel.Click += (_, _) => _canvas.ZoomActual();
        right.Children.Add(_zoomLabel);
        right.Children.Add(IconButton("", Strings.ZoomIn, () => _canvas.ZoomStep(+1)));
        right.Children.Add(IconButton("", Strings.ZoomFit, () => _canvas.ZoomFit()));
        right.Children.Add(Separator());

        _frameButton = new ToggleButton { Content = Icon("\uE81E"), Padding = new Thickness(9, 7, 9, 7) };
        Tip(_frameButton, Strings.Frame);
        var frameFlyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        _frameButton.Click += (_, _) =>
        {
            _frameButton.IsChecked = !_document.State.Presentation.IsNone; // el estado lo marca el documento
            frameFlyout.Content = BuildFramePanel();
            frameFlyout.ShowAt(_frameButton);
        };
        right.Children.Add(_frameButton);
        right.Children.Add(DragButton());
        right.Children.Add(Separator());

        var save = new Button { Content = Labeled("", Strings.Save) };
        Tip(save, Strings.SaveTip);
        save.Click += async (_, _) => await SaveAsync();
        right.Children.Add(save);
        var copy = new Button { Content = Labeled("", Strings.Copy) };
        Accent(copy);
        Tip(copy, Strings.CopyTip);
        copy.Click += (_, _) => Copy();
        right.Children.Add(copy);
        right.Children.Add(MoreButton());
        Grid.SetColumn(right, 2);
        toolbar.Children.Add(right);
        _root.Children.Add(toolbar);

        // --- Barra de propiedades
        _properties = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var propertiesHost = new ScrollViewer
        {
            Content = _properties,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
            Padding = new Thickness(12, 4, 12, 6),
            MinHeight = 44,
        };
        Grid.SetRow(propertiesHost, 1);
        _root.Children.Add(propertiesHost);

        // --- Lienzo
        var canvasBorder = new Border
        {
            Child = _canvas,
            BorderThickness = new Thickness(0, 1, 0, 1),
            BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(40, 128, 128, 128)),
        };
        Grid.SetRow(canvasBorder, 2);
        _root.Children.Add(canvasBorder);

        // --- Barra de estado
        var statusBar = new Grid { Padding = new Thickness(12, 4, 12, 6), ColumnSpacing = 16 };
        statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _status = new TextBlock { FontSize = 12, Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis };
        _cursorText = new TextBlock { FontSize = 12, Opacity = 0.7, MinWidth = 90, TextAlignment = TextAlignment.Right };
        _sizeText = new TextBlock { FontSize = 12, Opacity = 0.7 };
        _savedActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Visibility = Visibility.Collapsed };
        _savedActions.Children.Add(SmallButton(Strings.ShowInFolder, () => { if (_lastSavedPath is { } p) _host.ShowInFolder(p); }));
        _savedActions.Children.Add(SmallButton(Strings.OpenWith, () => { if (_lastSavedPath is { } p) _host.OpenWith(Hwnd, p); }));
        Grid.SetColumn(_savedActions, 1);
        statusBar.Children.Add(_savedActions);
        Grid.SetColumn(_cursorText, 2);
        Grid.SetColumn(_sizeText, 3);
        statusBar.Children.Add(_status);
        statusBar.Children.Add(_cursorText);
        statusBar.Children.Add(_sizeText);
        Grid.SetRow(statusBar, 3);
        _root.Children.Add(statusBar);

        Content = _root;
        ApplyTheme(host.Settings.Theme);

        _statusTimer = DispatcherQueue.CreateTimer();
        _statusTimer.Interval = TimeSpan.FromSeconds(4);
        _statusTimer.Tick += (t, _) =>
        {
            t.Stop();
            UpdateHint();
        };

        // --- Eventos
        _canvas.ToolChanged += OnToolChanged;
        _canvas.SelectionChanged += () =>
        {
            if (_canvas.CurrentTool == ToolKind.Select) RebuildProperties();
            UpdateHint();
        };
        _canvas.DocumentChanged += UpdateCommands;
        // Copia de recuperación (NFR-08): 2 s después del último cambio, en segundo plano.
        _recoveryTimer = DispatcherQueue.CreateTimer();
        _recoveryTimer.Interval = TimeSpan.FromSeconds(2);
        _recoveryTimer.IsRepeating = false;
        _recoveryTimer.Tick += (_, _) =>
        {
            if (_document.History.Version == _recoveryVersion) return;
            _recoveryVersion = _document.History.Version;
            _host.SaveRecovery(_document);
        };
        _canvas.DocumentChanged += () =>
        {
            _recoveryTimer.Stop();
            _recoveryTimer.Start();
        };
        _canvas.ViewChanged += UpdateCommands;
        _canvas.CursorMoved += p => _cursorText.Text = p is { } v ? $"{(int)MathF.Floor(v.X)}, {(int)MathF.Floor(v.Y)}" : "";
        _canvas.ColorPicked += OnColorPicked;
        _canvas.FirstDraw += () => FirstDraw?.Invoke();
        _canvas.GetTool<Tools.CropTool>(ToolKind.Crop).RectChanged += UpdateCropFields;

        _root.PreviewKeyDown += OnPreviewKeyDown;
        _root.PreviewKeyUp += (_, e) =>
        {
            if (e.Key == VirtualKey.Space) _canvas.SetSpaceDown(false);
        };
        Closed += (_, _) =>
        {
            Log.Info($"Editor: {_canvas.FrameStats}");
            _recoveryTimer.Stop();
            _host.ClearRecovery();
            SaveEditorSettings();
        };

        if (editor.Presentation.ApplyByDefault)
        {
            _document.History.Apply(_document.State.WithPresentation(editor.Presentation.ToPresentation()), "Borde y sombra");
            _document.History.EndMerge();
        }

        var startTool = editor.LastTool;
        _canvas.SetTool(startTool == ToolKind.Select ? ToolKind.Arrow : startTool);
        if (startTool == ToolKind.Select) _canvas.SetTool(ToolKind.Select);
        OnToolChanged();
        UpdateCommands();
        _root.Loaded += (_, _) => _canvas.FocusCanvas();
    }

    /// <summary>Tamaño inicial: la imagen al 100 % si cabe, como mucho el 90 % del área de trabajo.</summary>
    public void PlaceOnMonitor(RectInt32 workArea, double scale)
    {
        double chromeW = 48 * scale, chromeH = 200 * scale;
        int minW = (int)(980 * scale), minH = (int)(620 * scale);
        int w = (int)Math.Clamp(_document.BaseImage.Width + chromeW, minW, workArea.Width * 0.9);
        int h = (int)Math.Clamp(_document.BaseImage.Height + chromeH, minH, workArea.Height * 0.9);
        w = Math.Min(w, workArea.Width);
        h = Math.Min(h, workArea.Height);
        AppWindow.MoveAndResize(new RectInt32(workArea.X + (workArea.Width - w) / 2, workArea.Y + (workArea.Height - h) / 2, w, h));
    }

    // ---------------------------------------------------------------- Acciones

    private void Copy()
    {
        _canvas.FinishPendingEdit();
        try
        {
            var timer = PerfTimer.Start();
            var image = DocumentRenderer.Render(_document, _canvas.Device, _canvas.BaseBitmap);
            bool ok = _host.CopyImage(image);
            Log.Info($"Editor: copiado {image.Width}×{image.Height} en {timer.ElapsedMs:F0} ms");
            ShowStatus(ok ? Strings.CopiedToClipboard : Strings.CopyFailed);
        }
        catch (Exception ex)
        {
            Log.Error("Editor: fallo al copiar", ex);
            ShowStatus(Strings.CopyFailed);
        }
    }

    private async Task SaveAsync()
    {
        _canvas.FinishPendingEdit();
        try
        {
            var image = DocumentRenderer.Render(_document, _canvas.Device, _canvas.BaseBitmap);
            var path = await _host.QuickSaveAsync(image, _document.Info);
            OnSaved(path);
        }
        catch (Exception ex)
        {
            Log.Error("Editor: fallo al guardar", ex);
            ShowStatus(Strings.SaveFailed(ex.Message));
        }
    }

    private async Task SaveAsAsync()
    {
        _canvas.FinishPendingEdit();
        try
        {
            var path = await _host.SaveAsAsync(Hwnd, _document, () => DocumentRenderer.Render(_document, _canvas.Device, _canvas.BaseBitmap));
            if (path is not null) OnSaved(path);
        }
        catch (Exception ex)
        {
            Log.Error("Editor: fallo en Guardar como", ex);
            ShowStatus(Strings.SaveFailed(ex.Message));
        }
    }

    private void OnSaved(string path)
    {
        _lastSavedPath = path;
        _savedActions.Visibility = Visibility.Visible;
        ShowStatus(Strings.SavedTo(path));
    }

    private nint Hwnd => Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id);

    /// <summary>Botón que se arrastra a otra app (SAV-08): suelta un PNG con el nombre de la plantilla.</summary>
    /// <remarks>
    /// Es un <see cref="Border"/> y no un <see cref="Button"/>: el botón captura el puntero al
    /// pulsarlo y eso impide que WinUI inicie el arrastre.
    /// </remarks>
    private Border DragButton()
    {
        var idle = new SolidColorBrush(Windows.UI.Color.FromArgb(0x30, 0x80, 0x80, 0x80));
        var hover = new SolidColorBrush(Windows.UI.Color.FromArgb(0x50, 0x80, 0x80, 0x80));
        var button = new Border
        {
            Child = Icon("\uE7C3"),
            Padding = new Thickness(10, 8, 10, 8),
            CornerRadius = new CornerRadius(4),
            Background = idle,
            CanDrag = true,
            VerticalAlignment = VerticalAlignment.Center,
        };
        button.PointerEntered += (_, _) => button.Background = hover;
        button.PointerExited += (_, _) => button.Background = idle;
        Tip(button, Strings.DragImage);
        button.DragStarting += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            try
            {
                _canvas.FinishPendingEdit();
                var image = DocumentRenderer.Render(_document, _canvas.Device, _canvas.BaseBitmap);
                var path = await _host.CreateDragFileAsync(image, _document.Info);
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
                e.Data.RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                // Lista explícita: con AOT, la colección "[file]" es un tipo sintetizado sin CCW para WinRT (ADR-014).
                e.Data.SetStorageItems(new List<Windows.Storage.IStorageItem> { file });
                e.Data.SetBitmap(Windows.Storage.Streams.RandomAccessStreamReference.CreateFromFile(file));
                Log.Info($"Editor: arrastre preparado ({image.Width}×{image.Height})");
            }
            catch (Exception ex)
            {
                Log.Error("Editor: fallo al preparar el arrastre", ex);
                e.Cancel = true;
            }
            finally
            {
                deferral.Complete();
            }
        };
        return button;
    }

    private void SaveEditorSettings()
    {
        _canvas.FinishPendingEdit();
        var tool = _canvas.CurrentTool;
        if (tool is not (ToolKind.Eyedropper or ToolKind.Crop or ToolKind.Eraser)) _host.Settings.Editor.LastTool = tool;
        try { _host.SaveSettings(); }
        catch (Exception ex) { Log.Warn($"No se pudieron guardar los ajustes del editor: {ex.Message}"); }
    }

    // ---------------------------------------------------------------- Teclado

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (FocusManager.GetFocusedElement(_root.XamlRoot) is TextBox) return; // escribiendo texto o un número
        bool ctrl = IsDown(VirtualKey.Control), shift = IsDown(VirtualKey.Shift), alt = IsDown(VirtualKey.Menu);
        var mods = new Modifiers(shift, ctrl, alt);
        if (e.Key == VirtualKey.F12 && !ctrl && !alt)
        {
            // F12 = Guardar como (como en Office): Ctrl+Mayús+S suele ser el atajo global de captura.
            _ = SaveAsAsync();
            e.Handled = true;
            return;
        }
        e.Handled = ctrl ? HandleCtrlKey(e.Key, shift) : HandleKey(e.Key, mods);
    }

    private bool HandleCtrlKey(VirtualKey key, bool shift)
    {
        switch (key)
        {
            case VirtualKey.Z when shift:
            case VirtualKey.Y:
                _document.History.Redo();
                return true;
            case VirtualKey.Z:
                _document.History.Undo();
                return true;
            case VirtualKey.C:
                Copy();
                return true;
            case VirtualKey.S when shift:
                _ = SaveAsAsync();
                return true;
            case VirtualKey.S:
                _ = SaveAsync();
                return true;
            case VirtualKey.A:
                _canvas.SelectAll();
                return true;
            case VirtualKey.R:
                Orient(shift ? OrientationOp.RotateLeft : OrientationOp.RotateRight);
                return true;
            case VirtualKey.O:
                _host.OpenFileDialog(Hwnd);
                return true;
            case VirtualKey.Number0 or VirtualKey.NumberPad0:
                _canvas.ZoomFit();
                return true;
            case VirtualKey.Number1 or VirtualKey.NumberPad1:
                _canvas.ZoomActual();
                return true;
            case VirtualKey.Add or (VirtualKey)187: // '+' en el teclado principal
                _canvas.ZoomStep(+1);
                return true;
            case VirtualKey.Subtract or (VirtualKey)189: // '-'
                _canvas.ZoomStep(-1);
                return true;
            default:
                return false;
        }
    }

    private bool HandleKey(VirtualKey key, Modifiers mods)
    {
        if (key == VirtualKey.Space)
        {
            _canvas.SetSpaceDown(true);
            return true;
        }
        if (_canvas.HandleKey(key, mods)) return true;
        if (key is VirtualKey.Delete or VirtualKey.Back)
        {
            _canvas.DeleteSelection();
            return true;
        }
        if (mods.Alt) return false;
        foreach (var (kind, _, _, shortcut) in ToolDefs)
        {
            if (key != shortcut) continue;
            if (kind == ToolKind.Eyedropper) _eyedropperTarget = null;
            _canvas.SetTool(kind);
            return true;
        }
        return false;
    }

    private static bool IsDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    // ---------------------------------------------------------------- Estado de la interfaz

    private void OnToolChanged()
    {
        foreach (var (kind, button) in _toolButtons) button.IsChecked = kind == _canvas.CurrentTool;
        RebuildProperties();
        UpdateHint();
    }

    private void UpdateCommands()
    {
        _undo.IsEnabled = _document.History.CanUndo;
        _redo.IsEnabled = _document.History.CanRedo;
        _zoomLabel.Content = $"{_canvas.View.Zoom * 100:0} %";
        var output = _document.PresentedBounds;
        _sizeText.Text = $"{output.Width} × {output.Height} px";
        Title = $"{Strings.EditorTitle} · {_document.BaseImage.Width} × {_document.BaseImage.Height}";
        _frameButton.IsChecked = !_document.State.Presentation.IsNone;
    }

    private void ShowStatus(string text)
    {
        _status.Text = text;
        _statusTimer.Stop();
        _statusTimer.Start();
    }

    private void UpdateHint()
    {
        if (_statusTimer.IsRunning) return;
        _status.Text = _canvas.CurrentTool switch
        {
            ToolKind.Crop => Strings.CropHint,
            ToolKind.Eyedropper => Strings.EyedropperHint,
            ToolKind.Redact => Strings.RedactHint,
            ToolKind.Counter => Strings.CounterHint,
            ToolKind.Spotlight => Strings.SpotlightHint,
            _ when _canvas.Selection.Count > 0 => Strings.SelectionCount(_canvas.Selection.Count),
            _ => "",
        };
    }

    private void OnColorPicked(ArgbColor color)
    {
        var target = _eyedropperTarget;
        _eyedropperTarget = null;
        _host.Settings.Editor.AddRecentColor(color);
        ShowStatus(Strings.ColorPicked(color.ToString()));
        if (target is not null)
        {
            // La barra se reconstruye al volver a la herramienta anterior; aplicamos después.
            DispatcherQueue.TryEnqueue(() => target(color));
            return;
        }
        DispatcherQueue.TryEnqueue(() =>
        {
            if (EditContext() is { } ctx) ChangeStyle(ctx, s => s.Color = color.ToString(), "color");
            RebuildProperties();
        });
    }

    // ---------------------------------------------------------------- Propiedades (UI-04)

    private sealed record Context(ToolKind Kind, ToolStyleSettings Style, ToolKind ApplyAs);

    /// <summary>
    /// Qué estilo edita la barra: el de la herramienta de dibujo activa (se recuerda) o, con la
    /// herramienta de selección, el del primer objeto seleccionado (solo se aplica a la selección).
    /// </summary>
    private Context? EditContext()
    {
        var tool = _canvas.CurrentTool;
        if (tool is ToolKind.Pen or ToolKind.Highlighter or ToolKind.Arrow or ToolKind.Line or ToolKind.Rectangle or ToolKind.Ellipse
            or ToolKind.Text or ToolKind.Redact or ToolKind.Counter or ToolKind.Spotlight)
        {
            return new Context(tool, _host.Settings.Editor.StyleFor(tool), tool);
        }
        if (tool == ToolKind.Select && _canvas.SelectedObjects() is [var first, ..])
        {
            var kind = StyleFactory.ToolFor(first);
            return new Context(kind, StyleFactory.FromObject(first, _host.Settings.Editor.StyleFor(kind)), ToolKind.Select);
        }
        return null;
    }

    private void ChangeStyle(Context ctx, Action<ToolStyleSettings> change, string property)
    {
        change(ctx.Style);
        var updated = _canvas.SelectedObjects()
            .Select(o => StyleFactory.ApplyTo(o, ctx.Style, ctx.ApplyAs))
            .OfType<Annotation>()
            .ToList();
        if (updated.Count > 0) _canvas.Commit(_document.State.ReplaceAll(updated), "Estilo", "style:" + property);
        if (_canvas.Tool is Tools.TextTool text) text.UpdateStyle(ctx.Style);
    }

    private void RebuildProperties()
    {
        _properties.Children.Clear();
        _cropWidth = _cropHeight = null;
        if (_canvas.CurrentTool == ToolKind.Crop)
        {
            BuildCropProperties();
            return;
        }
        if (EditContext() is not { } ctx)
        {
            return;
        }

        var s = ctx.Style;
        var kind = ctx.Kind;
        if (kind == ToolKind.Redact)
        {
            BuildRedactProperties(ctx);
            return;
        }
        if (kind == ToolKind.Counter)
        {
            BuildCounterProperties(ctx);
            return;
        }
        if (kind == ToolKind.Spotlight)
        {
            BuildSpotlightProperties(ctx);
            return;
        }
        bool stroke = kind is not ToolKind.Text;
        bool hasDash = kind is ToolKind.Pen or ToolKind.Arrow or ToolKind.Line or ToolKind.Rectangle or ToolKind.Ellipse;

        _properties.Children.Add(ColorControl(Strings.Color, s.Color, c => ChangeStyle(ctx, st => st.Color = c, "color")));

        if (stroke)
        {
            _properties.Children.Add(Label(Strings.Width));
            _properties.Children.Add(Number(s.Width, 1, 100, v => ChangeStyle(ctx, st => st.Width = (float)v, "width")).View);
            _properties.Children.Add(Label(Strings.Opacity));
            var opacity = new Slider { Minimum = 5, Maximum = 100, StepFrequency = 5, Value = s.Opacity * 100, Width = 110, VerticalAlignment = VerticalAlignment.Center };
            opacity.ValueChanged += (_, e) => ChangeStyle(ctx, st => st.Opacity = (float)(e.NewValue / 100), "opacity");
            _properties.Children.Add(opacity);
        }
        if (hasDash)
        {
            _properties.Children.Add(Combo([Strings.DashSolid, Strings.DashDash, Strings.DashDot], (int)s.Dash,
                i => ChangeStyle(ctx, st => st.Dash = (DashStyle)i, "dash")));
        }
        if (kind == ToolKind.Arrow)
        {
            _properties.Children.Add(Combo([Strings.ArrowFilled, Strings.ArrowOpen, Strings.ArrowDouble], (int)s.Arrow,
                i => ChangeStyle(ctx, st => st.Arrow = (ArrowStyle)i, "arrow")));
        }
        if (kind is ToolKind.Rectangle or ToolKind.Ellipse)
        {
            _properties.Children.Add(Combo([Strings.FillOutline, Strings.FillFill, Strings.FillBoth], (int)s.Fill,
                i => ChangeStyle(ctx, st => st.Fill = (FillMode)i, "fill")));
            _properties.Children.Add(ColorControl(Strings.FillColor, s.FillColor, c => ChangeStyle(ctx, st => st.FillColor = c, "fillcolor")));
        }
        if (kind == ToolKind.Text)
        {
            var fonts = Fonts.Contains(s.FontFamily) ? Fonts : [s.FontFamily, .. Fonts];
            _properties.Children.Add(Label(Strings.Font));
            _properties.Children.Add(Combo(fonts, Array.IndexOf(fonts, s.FontFamily), i => ChangeStyle(ctx, st => st.FontFamily = fonts[i], "font"), 170));
            _properties.Children.Add(Label(Strings.Size));
            _properties.Children.Add(Number(s.FontSize, 6, 400, v => ChangeStyle(ctx, st => st.FontSize = (float)v, "fontsize")).View);
            _properties.Children.Add(Toggle("", Strings.Bold, s.Bold, v => ChangeStyle(ctx, st => st.Bold = v, "bold")));
            _properties.Children.Add(Separator());
            _properties.Children.Add(Check(Strings.TextBackground, s.TextBackground, v => ChangeStyle(ctx, st => st.TextBackground = v, "bg")));
            _properties.Children.Add(ColorControl(Strings.TextBackground, s.TextBackgroundColor, c => ChangeStyle(ctx, st =>
            {
                st.TextBackgroundColor = c;
                st.TextBackground = true;
            }, "bgcolor"), rebuild: true));
            _properties.Children.Add(Check(Strings.TextOutline, s.TextOutline, v => ChangeStyle(ctx, st => st.TextOutline = v, "outline")));
            _properties.Children.Add(ColorControl(Strings.TextOutline, s.TextOutlineColor, c => ChangeStyle(ctx, st =>
            {
                st.TextOutlineColor = c;
                st.TextOutline = true;
            }, "outlinecolor"), rebuild: true));
        }
        AddDeleteButton();
    }

    /// <summary>Censura (CEN-01…03): tipo, tamaño de bloque o intensidad, y color de la caja.</summary>
    private void BuildRedactProperties(Context ctx)
    {
        var s = ctx.Style;
        _properties.Children.Add(Combo([Strings.RedactPixelate, Strings.RedactBlur, Strings.RedactSolid], (int)s.Redaction, i =>
        {
            ChangeStyle(ctx, st => st.Redaction = (RedactionKind)i, "redaction");
            DispatcherQueue.TryEnqueue(RebuildProperties);
        }));
        if (s.Redaction == RedactionKind.Solid)
        {
            _properties.Children.Add(ColorControl(Strings.Color, s.Color, c => ChangeStyle(ctx, st => st.Color = c, "color")));
        }
        else
        {
            _properties.Children.Add(Label(s.Redaction == RedactionKind.Pixelate ? Strings.BlockSize : Strings.Strength));
            _properties.Children.Add(Number(s.RedactionStrength, RedactionObject.MinStrength, RedactionObject.MaxStrength,
                v => ChangeStyle(ctx, st => st.RedactionStrength = (float)v, "strength")).View);
        }
        AddDeleteButton();
    }

    /// <summary>Contador (DRW-07): color, tamaño y, si hay uno seleccionado, su número.</summary>
    private void BuildCounterProperties(Context ctx)
    {
        var s = ctx.Style;
        _properties.Children.Add(ColorControl(Strings.Color, s.Color, c => ChangeStyle(ctx, st => st.Color = c, "color")));
        _properties.Children.Add(Label(Strings.Size));
        _properties.Children.Add(Number(s.Width, CounterObject.MinRadius, CounterObject.MaxRadius, v => ChangeStyle(ctx, st => st.Width = (float)v, "width")).View);
        if (ctx.ApplyAs == ToolKind.Select && _canvas.SelectedObjects() is [CounterObject counter])
        {
            _properties.Children.Add(Label(Strings.Number));
            _properties.Children.Add(Number(counter.Number, 0, 9999, v =>
            {
                if (_document.State.Find(counter.Id) is CounterObject current)
                {
                    _canvas.Commit(_document.State.Replace(current with { Number = (int)v }), Strings.Number, "counter:number");
                }
            }).View);
        }
        AddDeleteButton();
    }

    /// <summary>Foco (DRW-08): forma de la zona y cuánto se oscurece el resto.</summary>
    private void BuildSpotlightProperties(Context ctx)
    {
        var s = ctx.Style;
        _properties.Children.Add(Combo([Strings.ShapeRectangle, Strings.ShapeEllipse], (int)s.SpotlightShape,
            i => ChangeStyle(ctx, st => st.SpotlightShape = (ShapeKind)i, "spotshape")));
        _properties.Children.Add(Label(Strings.Dim));
        var dim = new Slider { Minimum = 10, Maximum = 95, StepFrequency = 5, Value = s.Opacity * 100, Width = 120, VerticalAlignment = VerticalAlignment.Center };
        dim.ValueChanged += (_, e) => ChangeStyle(ctx, st => st.Opacity = (float)(e.NewValue / 100), "dim");
        _properties.Children.Add(dim);
        AddDeleteButton();
    }

    private void AddDeleteButton()
    {
        if (_canvas.CurrentTool != ToolKind.Select || _canvas.Selection.Count == 0) return;
        _properties.Children.Add(Separator());
        _properties.Children.Add(IconButton("", Strings.Delete, _canvas.DeleteSelection));
    }

    /// <summary>Panel de borde, esquinas y sombra (BRD-01…03). Los valores se recuerdan en los ajustes.</summary>
    private StackPanel BuildFramePanel()
    {
        var ps = _host.Settings.Editor.Presentation;
        var panel = new StackPanel { Spacing = 10, MinWidth = 300 };

        void Apply()
        {
            var next = _document.State.WithPresentation(ps.Border || ps.Corners || ps.Shadow ? ps.ToPresentation() : Presentation.None);
            _canvas.Commit(next, "Borde y sombra", "presentation");
            _canvas.ZoomFit();
        }

        StackPanel Row(params UIElement[] items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            foreach (var item in items) row.Children.Add(item);
            return row;
        }

        // Sin presentación activa, el panel muestra los últimos valores con las casillas desmarcadas.
        if (_document.State.Presentation.IsNone) ps.Border = ps.Corners = ps.Shadow = false;
        panel.Children.Add(new TextBlock { Text = Strings.Frame, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });

        panel.Children.Add(Row(
            Check(Strings.Border, ps.Border, v => { ps.Border = v; Apply(); }),
            Number(ps.BorderWidth, 1, 200, v => { ps.BorderWidth = (float)v; ps.Border = true; Apply(); }).View,
            ColorControl(Strings.Border, ps.BorderColor, c => { ps.BorderColor = c; ps.Border = true; Apply(); })));
        panel.Children.Add(Row(
            Check(Strings.Corners, ps.Corners, v => { ps.Corners = v; Apply(); }),
            Number(ps.CornerRadius, 1, 500, v => { ps.CornerRadius = (float)v; ps.Corners = true; Apply(); }).View));
        panel.Children.Add(Row(
            Check(Strings.Shadow, ps.Shadow, v => { ps.Shadow = v; Apply(); }),
            ColorControl(Strings.Shadow, ps.ShadowColor, c => { ps.ShadowColor = c; ps.Shadow = true; Apply(); })));
        panel.Children.Add(Row(
            Label(Strings.ShadowBlur),
            Number(ps.ShadowBlur, 0, 200, v => { ps.ShadowBlur = (float)v; ps.Shadow = true; Apply(); }).View,
            Label(Strings.ShadowOffset),
            Number(ps.ShadowOffsetY, -200, 200, v => { ps.ShadowOffsetY = (float)v; ps.Shadow = true; Apply(); }).View));
        panel.Children.Add(Check(Strings.ApplyToNewCaptures, ps.ApplyByDefault, v => ps.ApplyByDefault = v));
        return panel;
    }

    private void BuildCropProperties()
    {
        var crop = _canvas.GetTool<Tools.CropTool>(ToolKind.Crop);
        string[] aspects = [Strings.AspectFree, "1:1", "4:3", "16:9", "3:2", "9:16"];
        float?[] ratios = [null, 1, 4 / 3f, 16 / 9f, 3 / 2f, 9 / 16f];
        int current = Array.FindIndex(ratios, r => r == crop.Aspect);
        _properties.Children.Add(Combo(aspects, Math.Max(0, current), i => crop.SetAspect(ratios[i])));

        _cropWidth = Number(crop.PendingRect.Width, 1, _document.BaseImage.Width, v =>
        {
            if (!_updatingCropFields) crop.SetSize((int)v, crop.PendingRect.Height);
        });
        _cropHeight = Number(crop.PendingRect.Height, 1, _document.BaseImage.Height, v =>
        {
            if (!_updatingCropFields) crop.SetSize(crop.PendingRect.Width, (int)v);
        });
        _properties.Children.Add(_cropWidth.View);
        _properties.Children.Add(Label("×"));
        _properties.Children.Add(_cropHeight.View);
        _properties.Children.Add(Label("px"));

        var apply = new Button { Content = Strings.ApplyCrop };
        Accent(apply);
        apply.Click += (_, _) => crop.Apply();
        var reset = new Button { Content = Strings.ResetCrop };
        reset.Click += (_, _) => crop.Reset();
        _properties.Children.Add(apply);
        _properties.Children.Add(reset);
    }

    private void UpdateCropFields()
    {
        if (_cropWidth is null || _cropHeight is null) return;
        var r = _canvas.GetTool<Tools.CropTool>(ToolKind.Crop).PendingRect;
        _updatingCropFields = true;
        _cropWidth.Value = r.Width;
        _cropHeight.Value = r.Height;
        _updatingCropFields = false;
    }

    // ---------------------------------------------------------------- Controles

    private ColorButton ColorControl(string tooltip, string value, Action<string> onChange, bool rebuild = false)
    {
        var button = new ColorButton(tooltip, ArgbColor.Parse(value, ArgbColor.Red), () => _host.Settings.Editor.RecentColors);
        button.ColorChosen += c =>
        {
            _host.Settings.Editor.AddRecentColor(c);
            onChange(c.ToString());
            if (rebuild) RebuildProperties();
            _canvas.FocusCanvas();
        };
        button.EyedropperRequested += () =>
        {
            _eyedropperTarget = c =>
            {
                onChange(c.ToString());
                RebuildProperties();
            };
            _canvas.SetTool(ToolKind.Eyedropper);
        };
        return button;
    }

    private static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 };

    private static NumberInput Number(double value, double min, double max, Action<double> onChange)
    {
        var input = new NumberInput(value, min, max);
        input.ValueChanged += onChange;
        return input;
    }

    private ComboBox Combo(IReadOnlyList<string> items, int selected, Action<int> onChange, double width = double.NaN)
    {
        var combo = new ComboBox { VerticalAlignment = VerticalAlignment.Center, Width = width };
        foreach (var item in items) combo.Items.Add(item);
        combo.SelectedIndex = Math.Clamp(selected, 0, items.Count - 1);
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedIndex >= 0) onChange(combo.SelectedIndex);
        };
        return combo;
    }

    private static CheckBox Check(string text, bool value, Action<bool> onChange)
    {
        var check = new CheckBox { Content = text, IsChecked = value, MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        check.Click += (_, _) => onChange(check.IsChecked == true);
        return check;
    }

    private static ToggleButton Toggle(string glyph, string tooltip, bool value, Action<bool> onChange)
    {
        var toggle = new ToggleButton { Content = Icon(glyph), IsChecked = value, Padding = new Thickness(8, 6, 8, 6) };
        Tip(toggle, tooltip);
        toggle.Click += (_, _) => onChange(toggle.IsChecked == true);
        return toggle;
    }

    private Button MoreButton()
    {
        var more = new Button { Content = Icon(""), Padding = new Thickness(9, 7, 9, 7) };
        Tip(more, Strings.More);
        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem(Strings.OpenFile, "\uE8E5", () => _host.OpenFileDialog(Hwnd)));
        menu.Items.Add(MenuItem(Strings.SaveAsTip, "\uE792", () => _ = SaveAsAsync()));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Strings.PinToScreen, "\uE718", Pin));
        menu.Items.Add(MenuItem(Strings.ExtractText, "\uE8D2", () => _ = ExtractTextAsync()));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem(Strings.RotateRight, "\uE7AD", () => Orient(OrientationOp.RotateRight)));
        menu.Items.Add(MenuItem(Strings.RotateLeft, "\uE7AD", () => Orient(OrientationOp.RotateLeft)));
        menu.Items.Add(MenuItem(Strings.FlipHorizontal, "\uE8AB", () => Orient(OrientationOp.FlipHorizontal)));
        menu.Items.Add(MenuItem(Strings.FlipVertical, "\uE8AB", () => Orient(OrientationOp.FlipVertical)));
        menu.Items.Add(MenuItem(Strings.ResizeImage, "\uE740", () => ShowResize(more)));
        menu.Items.Add(new MenuFlyoutSeparator());
        // Tema: elementos normales con una marca. Con AOT, abrir un MenuFlyoutSubItem con
        // RadioMenuFlyoutItem termina el proceso (0xC000027B, ADR-014).
        var themeItems = new List<(string Value, MenuFlyoutItem Item)>();
        foreach (var (value, text) in new[] { ("system", Strings.ThemeSystem), ("light", Strings.ThemeLight), ("dark", Strings.ThemeDark) })
        {
            var item = new MenuFlyoutItem { Text = $"{Strings.Theme}: {text}" };
            item.Click += (_, _) =>
            {
                _host.Settings.Theme = value;
                ApplyTheme(value);
            };
            themeItems.Add((value, item));
            menu.Items.Add(item);
        }
        menu.Opening += (_, _) =>
        {
            foreach (var (value, item) in themeItems)
            {
                item.Icon = _host.Settings.Theme == value ? new FontIcon { Glyph = "\uE73E" } : null; // marca de verificación
            }
        };
        more.Flyout = menu;
        return more;
    }

    private MenuFlyoutItem MenuItem(string text, string glyph, Action onClick)
    {
        var item = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
        item.Click += (_, _) => onClick();
        return item;
    }

    // ---------------------------------------------------------------- Imagen (EDT-02/03)

    private void Orient(OrientationOp op)
    {
        _canvas.FinishPendingEdit();
        var label = op switch
        {
            OrientationOp.RotateRight => Strings.RotateRight,
            OrientationOp.RotateLeft => Strings.RotateLeft,
            OrientationOp.FlipHorizontal => Strings.FlipHorizontal,
            OrientationOp.FlipVertical => Strings.FlipVertical,
            _ => op.ToString(),
        };
        _canvas.Commit(DocumentOperations.Orient(_document, op), label);
        _document.History.EndMerge();
    }

    /// <summary>
    /// Cambiar tamaño (EDT-03): ancho y alto en píxeles o porcentaje, manteniendo la proporción.
    /// Las anotaciones, grosores y el recorte se escalan igual. Es un Flyout (verificado con AOT).
    /// </summary>
    private void ShowResize(FrameworkElement anchor)
    {
        var image = _document.BaseImage;
        int w0 = image.Width, h0 = image.Height;
        bool updating = false;
        var keep = new CheckBox { Content = Strings.KeepAspect, IsChecked = true };
        var width = new NumberInput(w0, 1, 20000, 70);
        var height = new NumberInput(h0, 1, 20000, 70);
        var percent = new NumberInput(100, 1, 1000, 60);
        width.ValueChanged += v =>
        {
            if (updating) return;
            updating = true;
            if (keep.IsChecked == true) height.Value = DocumentOperations.KeepAspect((int)v, w0, h0);
            percent.Value = Math.Round(v * 100.0 / w0);
            updating = false;
        };
        height.ValueChanged += v =>
        {
            if (updating) return;
            updating = true;
            if (keep.IsChecked == true) width.Value = DocumentOperations.KeepAspect((int)v, h0, w0);
            updating = false;
        };
        percent.ValueChanged += v =>
        {
            if (updating) return;
            updating = true;
            width.Value = Math.Max(1, Math.Round(w0 * v / 100));
            height.Value = Math.Max(1, Math.Round(h0 * v / 100));
            updating = false;
        };

        var flyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        var apply = new Button { Content = Strings.Apply, HorizontalAlignment = HorizontalAlignment.Right };
        Accent(apply);
        apply.Click += (_, _) =>
        {
            int w = (int)width.Value, h = (int)height.Value;
            flyout.Hide();
            if (w == w0 && h == h0) return;
            if ((long)w * h > 400_000_000)
            {
                ShowStatus(Strings.OpenFailed($"{w} × {h}"));
                return;
            }
            _canvas.FinishPendingEdit();
            _canvas.Commit(DocumentOperations.Resize(_document, w, h), Strings.ResizeImage);
            _document.History.EndMerge();
        };

        var grid = new Grid { RowSpacing = 8, ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        void Row(int r, string label, UIElement control)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = Label(label);
            Grid.SetRow(l, r);
            Grid.SetRow((FrameworkElement)control, r);
            Grid.SetColumn((FrameworkElement)control, 1);
            grid.Children.Add(l);
            grid.Children.Add(control);
        }
        Row(0, Strings.ImageWidth, width.View);
        Row(1, Strings.ImageHeight, height.View);
        Row(2, Strings.Percent, percent.View);
        var panel = new StackPanel { Spacing = 10, MinWidth = 220 };
        panel.Children.Add(new TextBlock { Text = Strings.ResizeImage.TrimEnd('…'), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        panel.Children.Add(grid);
        panel.Children.Add(keep);
        panel.Children.Add(apply);
        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }

    private void Pin()
    {
        _canvas.FinishPendingEdit();
        try
        {
            _host.Pin(DocumentRenderer.Render(_document, _canvas.Device, _canvas.BaseBitmap));
        }
        catch (Exception ex)
        {
            Log.Error("Editor: fallo al fijar", ex);
        }
    }

    private async Task ExtractTextAsync()
    {
        _canvas.FinishPendingEdit();
        try
        {
            var image = DocumentRenderer.Render(_document, _canvas.Device, _canvas.BaseBitmap);
            ShowStatus(await _host.ExtractTextAsync(image));
        }
        catch (Exception ex)
        {
            Log.Error("Editor: fallo en OCR", ex);
            ShowStatus(ex.Message);
        }
    }

    /// <summary>Icono del contador: un círculo con un 1.</summary>
    private static Grid CounterIcon()
    {
        var grid = new Grid { Width = 16, Height = 16 };
        grid.Children.Add(new Microsoft.UI.Xaml.Shapes.Ellipse
        {
            Stroke = new SolidColorBrush(Microsoft.UI.Colors.Gray),
            StrokeThickness = 1.3,
        });
        grid.Children.Add(new TextBlock
        {
            Text = "1",
            FontSize = 10,
            FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        });
        return grid;
    }

    /// <summary>Tema claro / oscuro / sistema (QOL-13), también en la barra de título.</summary>
    private void ApplyTheme(string theme)
    {
        _root.RequestedTheme = theme switch
        {
            "light" => ElementTheme.Light,
            "dark" => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        AppWindow.TitleBar.PreferredTheme = theme switch
        {
            "light" => TitleBarTheme.Light,
            "dark" => TitleBarTheme.Dark,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    /// <summary>
    /// Botón destacado con el color de acento del sistema. No se usa el recurso "AccentButtonStyle":
    /// con Native AOT el diccionario lo devuelve como DependencyObject y el cast a Style falla.
    /// </summary>
    private static void Accent(Button button)
    {
        var accent = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent);
        var hover = new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.AccentLight1);
        var light = 0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B > 150;
        var foreground = new SolidColorBrush(light ? Microsoft.UI.Colors.Black : Microsoft.UI.Colors.White);
        button.Background = new SolidColorBrush(accent);
        button.Foreground = foreground;
        button.BorderBrush = new SolidColorBrush(accent);
        button.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(hover);
        button.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(accent) { Opacity = 0.8 };
        button.Resources["ButtonForegroundPointerOver"] = foreground;
        button.Resources["ButtonForegroundPressed"] = foreground;
        button.Resources["ButtonBorderBrushPointerOver"] = new SolidColorBrush(hover);
    }

    private static void Tip(DependencyObject element, string text)
    {
        ToolTipService.SetToolTip(element, text);
    }

    private static FontIcon Icon(string glyph) => new() { Glyph = glyph, FontSize = 16 };

    private static StackPanel Labeled(string glyph, string text)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        panel.Children.Add(Icon(glyph));
        panel.Children.Add(new TextBlock { Text = text });
        return panel;
    }

    private Button IconButton(string glyph, string tooltip, Action onClick)
    {
        var button = new Button { Content = Icon(glyph), Padding = new Thickness(9, 7, 9, 7) };
        Tip(button, tooltip);
        button.Click += (_, _) =>
        {
            onClick();
            _canvas.FocusCanvas();
        };
        return button;
    }

    private Button SmallButton(string text, Action onClick)
    {
        var button = new Button { Content = text, FontSize = 12, Padding = new Thickness(8, 2, 8, 3) };
        button.Click += (_, _) => onClick();
        return button;
    }

    private static Border Separator() => new()
    {
        Width = 1,
        Margin = new Thickness(4, 6, 4, 6),
        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(60, 128, 128, 128)),
    };
}
