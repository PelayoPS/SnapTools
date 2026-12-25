using System.Diagnostics;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using SnapTools.Core.Diagnostics;
using SnapTools.Core.Document;
using SnapTools.Core.Geometry;
using SnapTools.Core.Imaging;
using SnapTools.Core.Localization;
using SnapTools.Core.Settings;
using SnapTools.Effects;
using Windows.Graphics;
using Windows.System;
using static SnapTools.Editor.UiKit;

namespace SnapTools.Editor;

/// <summary>
/// Ventana del editor: barra de herramientas, barra de propiedades contextual, lienzo y
/// barra de estado sobre fondo Mica. La interfaz se construye en código: sin XAML ni
/// bindings por reflexión, compatible con Native AOT.
/// </summary>
public sealed partial class EditorWindow : Window
{
    private static readonly (ToolKind Kind, string Glyph, Func<string> Tip, VirtualKey Key)[] ToolDefs =
    [
        (ToolKind.Select, "\uE7C9", () => Strings.ToolSelect, VirtualKey.V),
        (ToolKind.Arrow, "\uE72A", () => Strings.ToolArrow, VirtualKey.A),
        (ToolKind.Line, "\uE738", () => Strings.ToolLine, VirtualKey.L),
        (ToolKind.Rectangle, "\uE739", () => Strings.ToolRectangle, VirtualKey.R),
        (ToolKind.Ellipse, "\uEA3A", () => Strings.ToolEllipse, VirtualKey.E),
        (ToolKind.Pen, "\uEDC6", () => Strings.ToolPen, VirtualKey.P),
        (ToolKind.Highlighter, "\uE7E6", () => Strings.ToolHighlighter, VirtualKey.H),
        (ToolKind.Text, "\uE8D2", () => Strings.ToolText, VirtualKey.T),
        (ToolKind.Redact, "\uE72E", () => Strings.ToolRedact, VirtualKey.B),
        (ToolKind.Counter, "", () => Strings.ToolCounter, VirtualKey.N),
        (ToolKind.Spotlight, "\uE706", () => Strings.ToolSpotlight, VirtualKey.F),
        (ToolKind.Eraser, "\uE75C", () => Strings.ToolEraser, VirtualKey.X),
        (ToolKind.Crop, "\uE7A8", () => Strings.ToolCrop, VirtualKey.C),
        (ToolKind.Eyedropper, "\uEF3C", () => Strings.ToolEyedropper, VirtualKey.I),
    ];

    private static readonly string[] Fonts =
    [
        "Segoe UI", "Segoe UI Variable Display", "Arial", "Calibri", "Cambria", "Cascadia Code", "Consolas",
        "Comic Sans MS", "Georgia", "Impact", "Times New Roman", "Verdana",
    ];

    private readonly EditorDocument _document;
    private readonly IEditorHost _host;
    // Copia propia de los ajustes del editor y cómo estaban al abrirlo: al cerrar se guarda solo lo que ha cambiado aquí.
    private readonly EditorSettings _settings, _openedSettings;
    private readonly string _openedTheme;
    private string _theme;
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

    /// <param name="isProject">Es un proyecto guardado: conserva su borde y su sombra, no toma los de las capturas nuevas.</param>
    public EditorWindow(EditorDocument document, IEditorHost host, bool isProject = false)
    {
        _document = document;
        _host = host;
        _openedSettings = host.Settings.Editor.Clone();
        _settings = _openedSettings.Clone();
        _theme = _openedTheme = host.Settings.Theme;
        Title = $"{Strings.EditorTitle} · {document.BaseImage.Width} × {document.BaseImage.Height}";
        SystemBackdrop = new MicaBackdrop();

        var editor = _settings;
        _canvas = new EditorCanvas(document, kind => editor.StyleFor(kind));

        _root = new Grid();
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // --- Barra de herramientas
        var toolbar = new Grid { Padding = new Thickness(8, 6, 8, 2), ColumnSpacing = 8 };
        // Las herramientas ocupan el espacio libre y se desplazan si no caben: Nueva y Guardar/Copiar/Más siempre visibles.
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // La primera, como en la Herramienta Recortes.
        var newCapture = new Button { Content = Labeled("\uE710", Strings.NewCapture), VerticalAlignment = VerticalAlignment.Top };
        newCapture.Tip(Strings.NewCaptureTip);
        newCapture.Click += (_, _) => NewCapture();
        toolbar.Children.Add(newCapture);

        // Con el teclado, las herramientas son una sola parada de Tab y se recorren con las flechas.
        var tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            TabFocusNavigation = KeyboardNavigationMode.Once,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
        };
        foreach (var (kind, glyph, tip, _) in ToolDefs)
        {
            var button = new ToggleButton { Content = kind == ToolKind.Counter ? CounterIcon() : Icon(glyph), Padding = s_iconPadding };
            button.Tip(tip());
            button.Click += (_, _) =>
            {
                if (kind == ToolKind.Eyedropper) _eyedropperTarget = null;
                _canvas.SetTool(kind);
                button.IsChecked = true; // pulsar la herramienta activa no la desmarca
                ReturnFocus(button);
            };
            _toolButtons[kind] = button;
            tools.Children.Add(button);
            if (kind is ToolKind.Select or ToolKind.Ellipse or ToolKind.Text) tools.Children.Add(Separator());
        }

        _undo = IconButton("\uE7A7", Strings.Undo, Undo);
        _redo = IconButton("\uE7A6", Strings.Redo, Redo);
        tools.Children.Add(Separator());
        tools.Children.Add(_undo);
        tools.Children.Add(_redo);
        var toolsHost = HorizontalScroller(tools);
        Grid.SetColumn(toolsHost, 1);
        toolbar.Children.Add(toolsHost);

        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Top };
        _frameButton = new ToggleButton { Content = Icon("\uE81E"), Padding = s_iconPadding };
        _frameButton.Tip(Strings.Frame);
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

        var save = new Button { Content = Labeled("\uE74E", Strings.Save) };
        save.Tip(Strings.SaveTip);
        save.Click += async (_, _) => await SaveAsync();
        right.Children.Add(save);
        var copy = new Button { Content = Labeled("\uE8C8", Strings.Copy) };
        copy.Accent().Tip(Strings.CopyTip);
        copy.Click += (_, _) => Copy();
        right.Children.Add(copy);
        right.Children.Add(MoreButton());
        Grid.SetColumn(right, 2);
        toolbar.Children.Add(right);
        _root.Children.Add(toolbar);

        // --- Barra de propiedades
        _properties = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var propertiesHost = HorizontalScroller(_properties);
        propertiesHost.Padding = new Thickness(12, 4, 12, 6);
        propertiesHost.MinHeight = 44;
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
        var statusBar = new Grid { Padding = new Thickness(12, 3, 8, 3), ColumnSpacing = 16 };
        statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        for (int i = 0; i < 4; i++) statusBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _status = new TextBlock { FontSize = 12, Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        _cursorText = new TextBlock { FontSize = 12, Opacity = 0.7, MinWidth = 90, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _sizeText = new TextBlock { FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        _zoomLabel = SmallButton("", () => _canvas.ZoomActual());
        _zoomLabel.MinWidth = 56;
        _zoomLabel.Tip(Strings.ZoomActual);
        // El zoom va aquí y no arriba: así todas las herramientas caben con el ancho mínimo de la ventana.
        var zoom = Horizontal(2,
            IconButton("\uE71F", Strings.ZoomOut, () => _canvas.ZoomStep(-1), small: true),
            _zoomLabel,
            IconButton("\uE8A3", Strings.ZoomIn, () => _canvas.ZoomStep(+1), small: true),
            IconButton("\uE9A6", Strings.ZoomFit, () => _canvas.ZoomFit(), small: true));
        _savedActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Visibility = Visibility.Collapsed };
        _savedActions.Children.Add(SmallButton(Strings.ShowInFolder, () => { if (_lastSavedPath is { } p) _host.ShowInFolder(p); }));
        _savedActions.Children.Add(SmallButton(Strings.OpenWith, () => { if (_lastSavedPath is { } p) _host.OpenWith(Hwnd, p); }));
        Grid.SetColumn(_savedActions, 1);
        statusBar.Children.Add(_savedActions);
        Grid.SetColumn(_cursorText, 2);
        Grid.SetColumn(_sizeText, 3);
        Grid.SetColumn(zoom, 4);
        statusBar.Children.Add(_status);
        statusBar.Children.Add(_cursorText);
        statusBar.Children.Add(_sizeText);
        statusBar.Children.Add(zoom);
        Grid.SetRow(statusBar, 3);
        _root.Children.Add(statusBar);

        Content = _root;
        ApplyTheme(this, _root, _theme);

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
            ShowSelectionProperties();
            UpdateHint();
            AnnounceSelection();
        };
        _canvas.DocumentChanged += UpdateCommands;
        // Copia de recuperación: 2 s después del último cambio, en segundo plano.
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
        _canvas.ViewChanged += UpdateZoomLabel; // el resto de UpdateCommands solo cambia con el documento
        _canvas.CursorMoved += p => _cursorText.Text = p is { } v ? $"{(int)MathF.Floor(v.X)}, {(int)MathF.Floor(v.Y)}" : "";
        _canvas.ColorPicked += OnColorPicked;
        _canvas.FirstDraw += () => FirstDraw?.Invoke();
        _canvas.GetTool<Tools.CropTool>(ToolKind.Crop).RectChanged += UpdateCropFields;

        _root.PreviewKeyDown += OnPreviewKeyDown;
        _root.PreviewKeyUp += (_, e) =>
        {
            if (e.Key == VirtualKey.Space) _canvas.SetSpaceDown(false);
        };
        AppWindow.Closing += OnClosing;
        Closed += (_, _) =>
        {
            Log.Info($"Editor: {_canvas.FrameStats}");
            _recoveryTimer.Stop();
            _host.ClearRecovery();
            SaveEditorSettings();
        };

        if (editor.Presentation.ApplyByDefault && !isProject)
        {
            _document.History.Apply(_document.State.WithPresentation(editor.Presentation.ToPresentation()), "Borde y sombra");
            _document.History.EndMerge();
        }
        _savedState = _document.State; // así se ha abierto: todavía no hay nada que perder

        var startTool = editor.LastTool;
        _canvas.SetTool(startTool == ToolKind.Select ? ToolKind.Arrow : startTool);
        if (startTool == ToolKind.Select) _canvas.SetTool(ToolKind.Select);
        OnToolChanged();
        UpdateCommands();
        _root.Loaded += (_, _) => _canvas.FocusCanvas();
    }

    /// <summary>Tamaño inicial: la imagen al 100 % si cabe y, como mínimo, el ancho en el que se ven todos los botones.</summary>
    public void PlaceOnMonitor(PixelRect workArea, double scale)
    {
        var image = _document.BaseImage;
        var (x, y, w, h) = WindowPlacement.Center(workArea, image.Width + 48 * scale, image.Height + 200 * scale,
            minWidth: 1070 * scale, minHeight: 620 * scale);
        AppWindow.MoveAndResize(new RectInt32(x, y, w, h));
    }

    // ---------------------------------------------------------------- Acciones

    /// <summary>Otra captura. Esta ventana se minimiza, así que no se pierde lo que tenga sin guardar.</summary>
    private void NewCapture()
    {
        _canvas.FinishPendingEdit();
        try
        {
            _host.NewCapture(Hwnd);
        }
        catch (Exception ex)
        {
            Log.Error("Editor: no se pudo empezar otra captura", ex);
            ShowStatus(ex.Message);
        }
    }

    private void Copy()
    {
        try
        {
            var timer = PerfTimer.Start();
            var image = _canvas.RenderOutput();
            bool ok = _host.CopyImage(image);
            if (ok) _savedState = _document.State;
            Log.Info($"Editor: copiado {image.Width}×{image.Height} en {timer.ElapsedMs:F0} ms");
            ShowStatus(ok ? Strings.CopiedToClipboard : Strings.CopyFailed);
        }
        catch (Exception ex)
        {
            Log.Error("Editor: fallo al copiar", ex);
            ShowStatus(Strings.CopyFailed);
        }
    }

    /// <returns>True si se ha guardado.</returns>
    private Task<bool> SaveAsync() => TrackSave(async () => await _host.QuickSaveAsync(_canvas.RenderOutput(), _document.Info));

    /// <returns>False si se cancela o falla.</returns>
    private Task<bool> SaveAsAsync() => TrackSave(() => _host.SaveAsAsync(Hwnd, _document, _canvas.RenderOutput));

    /// <summary>Guardados en marcha: cerrar la ventana los espera, porque con ella termina el proceso.</summary>
    private Task _saves = Task.CompletedTask;

    private Task<bool> TrackSave(Func<Task<string?>> save)
    {
        var task = SaveCoreAsync(save);
        _saves = Task.WhenAll(_saves, task);
        return task;
    }

    private async Task<bool> SaveCoreAsync(Func<Task<string?>> save)
    {
        try
        {
            _canvas.FinishPendingEdit();
            var state = _document.State; // lo que se dibuje mientras se guarda ya no va en el archivo
            if (await save() is not { } path) return false;
            _savedState = state;
            OnSaved(path);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Editor: fallo al guardar", ex);
            ShowStatus(Strings.SaveFailed(ex.Message));
            return false;
        }
    }

    // ---------------------------------------------------------------- Cerrar

    /// <summary>
    /// Lo último que se ha guardado o copiado. Se compara por referencia: los estados son inmutables y
    /// deshacer hasta aquí devuelve este mismo.
    /// </summary>
    private DocumentState _savedState;
    private bool _closeConfirmed, _confirmingClose;

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        if (_closeConfirmed) return;
        _canvas.FinishPendingEdit();
        if (_saves.IsCompleted && ReferenceEquals(_document.State, _savedState)) return;
        e.Cancel = true;
        if (!_confirmingClose) _ = ConfirmCloseAsync();
    }

    private async Task ConfirmCloseAsync()
    {
        _confirmingClose = true;
        try
        {
            await _saves;
            await Task.Yield(); // el diálogo no puede abrirse dentro del propio evento de cierre
            if (!ReferenceEquals(_document.State, _savedState))
            {
                bool close = _host.AskUnsaved(Hwnd) switch
                {
                    UnsavedChoice.Save => await SaveAsync(),
                    UnsavedChoice.SaveAs => await SaveAsAsync(),
                    UnsavedChoice.Discard => true,
                    _ => false,
                };
                if (!close) return;
            }
        }
        catch (Exception ex)
        {
            Log.Error("Editor: no se pudo preguntar por los cambios sin guardar", ex);
            ShowStatus(ex.Message);
            _closeConfirmed = true; // la próxima vez se cierra: la ventana no puede quedarse sin forma de cerrarla
            return;
        }
        finally
        {
            _confirmingClose = false;
        }
        _closeConfirmed = true;
        Close();
    }

    private void OnSaved(string path)
    {
        _lastSavedPath = path;
        _savedActions.Visibility = Visibility.Visible;
        ShowStatus(Strings.SavedTo(path));
    }

    private nint Hwnd => Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id);

    /// <summary>Botón que se arrastra a otra app: suelta un PNG con el nombre de la plantilla.</summary>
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
        button.Tip(Strings.DragImage);
        button.DragStarting += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            try
            {
                var image = _canvas.RenderOutput();
                var path = await _host.CreateDragFileAsync(image, _document.Info);
                var file = await Windows.Storage.StorageFile.GetFileFromPathAsync(path);
                e.Data.RequestedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Copy;
                // Lista explícita: con AOT, la colección "[file]" es un tipo sintetizado sin CCW para WinRT.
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
        if (tool.IsRememberable()) _settings.LastTool = tool;
        try
        {
            _host.SaveSettings(s =>
            {
                s.Editor.MergeChanges(_openedSettings, _settings);
                if (_theme != _openedTheme) s.Theme = _theme;
            });
        }
        catch (Exception ex) { Log.Warn($"No se pudieron guardar los ajustes del editor: {ex.Message}"); }
    }

    // ---------------------------------------------------------------- Teclado

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var focused = FocusManager.GetFocusedElement(_root.XamlRoot);
        if (focused is TextBox) return; // escribiendo texto o un número
        bool ctrl = IsDown(VirtualKey.Control), shift = IsDown(VirtualKey.Shift), alt = IsDown(VirtualKey.Menu);
        var mods = new Modifiers(shift, ctrl, alt);
        if (e.Key == VirtualKey.F12 && !ctrl && !alt)
        {
            // F12 = Guardar como (como en Office): Ctrl+Mayús+S suele ser el atajo global de captura.
            _ = SaveAsAsync();
            e.Handled = true;
            return;
        }
        // Si se ha llegado a un botón o una lista con el teclado, Espacio, Intro, Tab y las flechas son suyos.
        bool onControl = !_canvas.HasFocus && focused is Control { FocusState: FocusState.Keyboard };
        e.Handled = ctrl ? HandleCtrlKey(e.Key, shift, onControl) : onControl ? HandleControlKey(e.Key, mods, focused) : HandleKey(e.Key, mods);
    }

    /// <summary>Teclas del editor que no estorban al control que tiene el foco.</summary>
    private bool HandleControlKey(VirtualKey key, Modifiers mods, object? focused)
    {
        switch (key)
        {
            case VirtualKey.Escape:
                _canvas.FocusCanvas();
                return true;
            case VirtualKey.Delete:
                DeleteSelection();
                return true;
            default:
                return focused is not ComboBox && SelectToolByKey(key, mods); // en una lista, las letras buscan
        }
    }

    /// <summary>Tras pulsar un botón con el ratón, el teclado vuelve al lienzo; con el teclado, el foco se queda donde está.</summary>
    private void ReturnFocus(Control pressed)
    {
        if (pressed.FocusState != FocusState.Keyboard) _canvas.FocusCanvas();
    }

    private bool HandleCtrlKey(VirtualKey key, bool shift, bool onControl)
    {
        switch (key)
        {
            case VirtualKey.Z when shift:
            case VirtualKey.Y:
                Redo();
                return true;
            case VirtualKey.Z:
                Undo();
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
            case VirtualKey.N:
                NewCapture();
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
            case VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down when !onControl:
                return _canvas.HandleKey(key, new Modifiers(shift, Ctrl: true, Alt: false));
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
        if (key == VirtualKey.Tab && !_canvas.HasFocus) return false; // mueve el foco desde el botón pulsado
        if (_canvas.HandleKey(key, mods)) return true;
        if (key is VirtualKey.Delete or VirtualKey.Back)
        {
            DeleteSelection();
            return true;
        }
        return SelectToolByKey(key, mods);
    }

    private bool SelectToolByKey(VirtualKey key, Modifiers mods)
    {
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
        UpdateZoomLabel();
        var output = _document.PresentedBounds;
        _sizeText.Text = $"{output.Width} × {output.Height} px";
        Title = $"{Strings.EditorTitle} · {_document.BaseImage.Width} × {_document.BaseImage.Height}";
        _frameButton.IsChecked = !_document.State.Presentation.IsNone;
    }

    private void UpdateZoomLabel()
    {
        var zoom = $"{_canvas.View.Zoom * 100:0} %";
        if (_zoomLabel.Content as string == zoom) return;
        _zoomLabel.Content = zoom;
        _zoomLabel.Named($"{zoom}. {Strings.ZoomActual}");
    }

    private void ShowStatus(string text)
    {
        _status.Text = text;
        _statusTimer.Stop();
        _statusTimer.Start();
        Announce(_status, text);
    }

    private void Undo()
    {
        if (_document.History.Undo()) ShowSelectionStyle();
    }

    private void Redo()
    {
        if (_document.History.Redo()) ShowSelectionStyle();
    }

    /// <summary>Al deshacer o rehacer, el objeto elegido puede tener otro color o grosor: la barra lo refleja.</summary>
    private void ShowSelectionStyle()
    {
        if (_canvas.CurrentTool is ToolKind.Select or ToolKind.Text && _canvas.Selection.Count > 0) RebuildProperties();
    }

    private void DeleteSelection()
    {
        if (_canvas.Selection.Count == 0) return;
        _canvas.DeleteSelection();
        Announce(_status, Strings.ObjectDeleted);
    }

    /// <summary>Lee qué objeto se ha elegido: el lienzo es una imagen y el lector de pantalla no ve lo que hay dentro.</summary>
    private void AnnounceSelection()
    {
        switch (_canvas.SelectedObjects())
        {
            case [var only]:
                var name = Strings.ObjectName(StyleFactory.ToolFor(only));
                if (only is TextObject text) name += $": {text.Text}";
                else if (only is CounterObject counter) name += $" {counter.Number}";
                var objects = _document.State.Objects;
                Announce(_status, Strings.ObjectPosition(name, objects.IndexOf(only) + 1, objects.Count));
                break;
            case { Count: > 1 } several:
                Announce(_status, Strings.SelectionCount(several.Count));
                break;
        }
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
            ToolKind.Select when _document.State.Objects.Count > 0 => Strings.SelectHint,
            _ => "",
        };
    }

    private void OnColorPicked(ArgbColor color)
    {
        var target = _eyedropperTarget;
        _eyedropperTarget = null;
        _settings.AddRecentColor(color);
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

    // ---------------------------------------------------------------- Propiedades

    /// <param name="Kind">Tipo de objeto al que pertenecen las propiedades.</param>
    /// <param name="Style">Lo que muestra la barra.</param>
    /// <param name="ApplyAs">Herramienta activa.</param>
    private sealed record Context(ToolKind Kind, ToolStyleSettings Style, ToolKind ApplyAs)
    {
        /// <summary>
        /// Objetos que se editan; null = los que estén seleccionados al hacer el cambio. Se fijan al
        /// montar la barra: un número escrito se confirma al perder el foco, cuando la selección puede ser ya otra.
        /// </summary>
        public int[]? Targets { get; set; }
    }

    private Context? _shown;

    /// <summary>
    /// Qué estilo edita la barra: el de la herramienta de dibujo activa (se recuerda) o, con la
    /// herramienta de selección, el del primer objeto seleccionado (solo se aplica a la selección).
    /// </summary>
    private Context? EditContext()
    {
        var tool = _canvas.CurrentTool;
        if (tool is ToolKind.Pen or ToolKind.Highlighter or ToolKind.Arrow or ToolKind.Line or ToolKind.Rectangle or ToolKind.Ellipse
            or ToolKind.Redact or ToolKind.Counter or ToolKind.Spotlight)
        {
            return new Context(tool, _settings.StyleFor(tool), tool);
        }
        if (tool == ToolKind.Text)
        {
            // Con un texto elegido (se está editando o se acaba de escribir), la barra muestra el suyo.
            var remembered = _settings.StyleFor(tool);
            return _canvas.SelectedObjects() is [TextObject text]
                ? new Context(tool, StyleFactory.FromObject(text, remembered), tool) { Targets = [text.Id] }
                : new Context(tool, remembered, tool) { Targets = [] };
        }
        if (tool == ToolKind.Select && _canvas.SelectedObjects() is [var first, ..])
        {
            var kind = StyleFactory.ToolFor(first);
            return new Context(kind, StyleFactory.FromObject(first, _settings.StyleFor(kind)), ToolKind.Select) { Targets = [.. _canvas.Selection] };
        }
        return null;
    }

    private void ChangeStyle(Context ctx, Action<ToolStyleSettings> change, string property)
    {
        change(ctx.Style);
        if (ctx.ApplyAs != ToolKind.Select && _settings.StyleFor(ctx.ApplyAs) is var remembered && !ReferenceEquals(remembered, ctx.Style))
        {
            change(remembered); // lo que se cambia con una herramienta de dibujo se recuerda para lo siguiente
        }
        var targets = ctx.Targets is { } ids ? _document.State.Objects.Where(o => ids.Contains(o.Id)) : _canvas.SelectedObjects();
        var updated = targets
            .Select(o => StyleFactory.Restyle(o, change, ctx.Kind, ctx.ApplyAs))
            .OfType<Annotation>()
            // Otra letra u otro tamaño ocupan otra cosa: el fondo y el marco del texto salen de su medida.
            .Select(o => o is TextObject t ? t with { Size = AnnotationRenderer.MeasureText(_canvas.Device, t.Text, t.Style) } : o)
            .Where(o => o != _document.State.Find(o.Id)) // sin cambios no hay nada que deshacer ni que guardar
            .ToList();
        if (updated.Count > 0) _canvas.Commit(_document.State.ReplaceAll(updated), "Estilo", "style:" + property);
        _canvas.Tool.OnStyleChanged(change);
    }

    /// <summary>La barra sigue a la selección con las herramientas de selección y de texto.</summary>
    private void ShowSelectionProperties()
    {
        if (_canvas.CurrentTool == ToolKind.Text)
        {
            // Pulsar un botón de la barra confirma el texto que se escribía. Rehacer la barra en ese
            // momento se llevaría el botón antes de que llegue el clic, y no hace falta: el estilo es el mismo.
            int[] ids = [.. _canvas.Selection];
            bool editingAnother = _canvas.GetTool<Tools.TextTool>(ToolKind.Text).IsEditingExisting;
            if (!editingAnother && ids.Length > 0 && _shown is { Kind: ToolKind.Text, Targets: { } shown } && (shown.Length == 0 || shown.SequenceEqual(ids)))
            {
                _shown.Targets = ids;
                return;
            }
        }
        else if (_canvas.CurrentTool != ToolKind.Select)
        {
            return;
        }
        RebuildProperties();
    }

    private void RebuildProperties()
    {
        _properties.Children.Clear();
        _cropWidth = _cropHeight = null;
        _shown = null;
        if (_canvas.CurrentTool == ToolKind.Crop)
        {
            BuildCropProperties();
            return;
        }
        if (EditContext() is not { } ctx) return;

        _shown = ctx;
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
            _properties.Children.Add(Number(Strings.Width, s.Width, 1, 100, v => ChangeStyle(ctx, st => st.Width = (float)v, "width")).View);
            _properties.Children.Add(Label(Strings.Opacity));
            var opacity = new Slider { Minimum = 5, Maximum = 100, StepFrequency = 5, Value = s.Opacity * 100, Width = 110, VerticalAlignment = VerticalAlignment.Center }.Named(Strings.Opacity);
            opacity.ValueChanged += (_, e) => ChangeStyle(ctx, st => st.Opacity = (float)(e.NewValue / 100), "opacity");
            _properties.Children.Add(opacity);
        }
        if (hasDash)
        {
            _properties.Children.Add(Combo(Strings.DashStyleName, [Strings.DashSolid, Strings.DashDash, Strings.DashDot], (int)s.Dash,
                i => ChangeStyle(ctx, st => st.Dash = (DashStyle)i, "dash")));
        }
        if (kind == ToolKind.Arrow)
        {
            _properties.Children.Add(Combo(Strings.ArrowStyleName, [Strings.ArrowFilled, Strings.ArrowOpen, Strings.ArrowDouble], (int)s.Arrow,
                i => ChangeStyle(ctx, st => st.Arrow = (ArrowStyle)i, "arrow")));
        }
        if (kind is ToolKind.Rectangle or ToolKind.Ellipse)
        {
            _properties.Children.Add(Combo(Strings.FillModeName, [Strings.FillOutline, Strings.FillFill, Strings.FillBoth], (int)s.Fill,
                i => ChangeStyle(ctx, st => st.Fill = (FillMode)i, "fill")));
            _properties.Children.Add(ColorControl(Strings.FillColor, s.FillColor, c => ChangeStyle(ctx, st => st.FillColor = c, "fillcolor")));
        }
        if (kind == ToolKind.Text)
        {
            var fonts = Fonts.Contains(s.FontFamily) ? Fonts : [s.FontFamily, .. Fonts];
            _properties.Children.Add(Label(Strings.Font));
            _properties.Children.Add(Combo(Strings.Font, fonts, Array.IndexOf(fonts, s.FontFamily), i => ChangeStyle(ctx, st => st.FontFamily = fonts[i], "font"), 170));
            _properties.Children.Add(Label(Strings.Size));
            _properties.Children.Add(Number(Strings.Size, s.FontSize, 6, 400, v => ChangeStyle(ctx, st => st.FontSize = (float)v, "fontsize")).View);
            _properties.Children.Add(Toggle("\uE8DD", Strings.Bold, s.Bold, v => ChangeStyle(ctx, st => st.Bold = v, "bold")));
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

    /// <summary>Censura: tipo, tamaño de bloque o intensidad, y color de la caja.</summary>
    private void BuildRedactProperties(Context ctx)
    {
        var s = ctx.Style;
        _properties.Children.Add(Combo(Strings.RedactionKindName, [Strings.RedactPixelate, Strings.RedactBlur, Strings.RedactSolid], (int)s.Redaction, i =>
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
            var strength = s.Redaction == RedactionKind.Pixelate ? Strings.BlockSize : Strings.Strength;
            _properties.Children.Add(Label(strength));
            _properties.Children.Add(Number(strength, s.RedactionStrength, RedactionObject.MinStrength, RedactionObject.MaxStrength,
                v => ChangeStyle(ctx, st => st.RedactionStrength = (float)v, "strength")).View);
        }
        AddDeleteButton();
    }

    /// <summary>Contador: color, tamaño y, si hay uno seleccionado, su número.</summary>
    private void BuildCounterProperties(Context ctx)
    {
        var s = ctx.Style;
        _properties.Children.Add(ColorControl(Strings.Color, s.Color, c => ChangeStyle(ctx, st => st.Color = c, "color")));
        _properties.Children.Add(Label(Strings.Size));
        _properties.Children.Add(Number(Strings.Size, s.Width, CounterObject.MinRadius, CounterObject.MaxRadius, v => ChangeStyle(ctx, st => st.Width = (float)v, "width")).View);
        if (ctx.ApplyAs == ToolKind.Select && _canvas.SelectedObjects() is [CounterObject counter])
        {
            _properties.Children.Add(Label(Strings.Number));
            _properties.Children.Add(Number(Strings.Number, counter.Number, 0, 9999, v =>
            {
                if (_document.State.Find(counter.Id) is CounterObject current)
                {
                    _canvas.Commit(_document.State.Replace(current with { Number = (int)v }), Strings.Number, "counter:number");
                }
            }).View);
        }
        AddDeleteButton();
    }

    /// <summary>Foco: forma de la zona y cuánto se oscurece el resto.</summary>
    private void BuildSpotlightProperties(Context ctx)
    {
        var s = ctx.Style;
        _properties.Children.Add(Combo(Strings.SpotlightShapeName, [Strings.ShapeRectangle, Strings.ShapeEllipse], (int)s.SpotlightShape,
            i => ChangeStyle(ctx, st => st.SpotlightShape = (ShapeKind)i, "spotshape")));
        _properties.Children.Add(Label(Strings.Dim));
        var dim = new Slider { Minimum = 10, Maximum = 95, StepFrequency = 5, Value = s.Opacity * 100, Width = 120, VerticalAlignment = VerticalAlignment.Center }.Named(Strings.Dim);
        dim.ValueChanged += (_, e) => ChangeStyle(ctx, st => st.Opacity = (float)(e.NewValue / 100), "dim");
        _properties.Children.Add(dim);
        AddDeleteButton();
    }

    private void AddDeleteButton()
    {
        if (_canvas.CurrentTool != ToolKind.Select || _canvas.Selection.Count == 0) return;
        _properties.Children.Add(Separator());
        _properties.Children.Add(IconButton("\uE74D", Strings.Delete, () =>
        {
            DeleteSelection();
            _canvas.FocusCanvas(); // el botón desaparece con la selección
        }));
    }

    /// <summary>Panel de borde, esquinas y sombra. Los valores se recuerdan en los ajustes.</summary>
    private StackPanel BuildFramePanel()
    {
        // Una copia con lo que tiene el documento: abrir el panel no cambia lo recordado, que es también
        // lo que reciben las capturas nuevas.
        var ps = _settings.Presentation.With(_document.State.Presentation);
        var panel = new StackPanel { Spacing = 10, MinWidth = 300 };

        void Apply()
        {
            bool any = ps.Border || ps.Corners || ps.Shadow;
            if (any) _settings.Presentation = ps with { };
            var next = _document.State.WithPresentation(any ? ps.ToPresentation() : Presentation.None);
            _canvas.Commit(next, "Borde y sombra", "presentation");
            _canvas.ZoomFit();
        }

        panel.Children.Add(Heading(Strings.Frame, 14, AutomationHeadingLevel.Level1));

        panel.Children.Add(Horizontal(8,
            Check(Strings.Border, ps.Border, v => { ps.Border = v; Apply(); }),
            Number(Strings.BorderWidthName, ps.BorderWidth, 1, 200, v => { ps.BorderWidth = (float)v; ps.Border = true; Apply(); }).View,
            ColorControl(Strings.Border, ps.BorderColor, c => { ps.BorderColor = c; ps.Border = true; Apply(); })));
        panel.Children.Add(Horizontal(8,
            Check(Strings.Corners, ps.Corners, v => { ps.Corners = v; Apply(); }),
            Number(Strings.CornerRadiusName, ps.CornerRadius, 1, 500, v => { ps.CornerRadius = (float)v; ps.Corners = true; Apply(); }).View));
        panel.Children.Add(Horizontal(8,
            Check(Strings.Shadow, ps.Shadow, v => { ps.Shadow = v; Apply(); }),
            ColorControl(Strings.Shadow, ps.ShadowColor, c => { ps.ShadowColor = c; ps.Shadow = true; Apply(); })));
        panel.Children.Add(Horizontal(8,
            Label(Strings.ShadowBlur),
            Number(Strings.ShadowBlur, ps.ShadowBlur, 0, 200, v => { ps.ShadowBlur = (float)v; ps.Shadow = true; Apply(); }).View,
            Label(Strings.ShadowOffset),
            Number(Strings.ShadowOffset, ps.ShadowOffsetY, -200, 200, v => { ps.ShadowOffsetY = (float)v; ps.Shadow = true; Apply(); }).View));
        panel.Children.Add(Check(Strings.ApplyToNewCaptures, ps.ApplyByDefault, v => _settings.Presentation.ApplyByDefault = ps.ApplyByDefault = v));
        return panel;
    }

    private void BuildCropProperties()
    {
        var crop = _canvas.GetTool<Tools.CropTool>(ToolKind.Crop);
        string[] aspects = [Strings.AspectFree, "1:1", "4:3", "16:9", "3:2", "9:16"];
        float?[] ratios = [null, 1, 4 / 3f, 16 / 9f, 3 / 2f, 9 / 16f];
        int current = Array.FindIndex(ratios, r => r == crop.Aspect);
        _properties.Children.Add(Combo(Strings.AspectName, aspects, Math.Max(0, current), i => crop.SetAspect(ratios[i])));

        _cropWidth = Number(Strings.ImageWidth, crop.PendingRect.Width, 1, _document.BaseImage.Width, v =>
        {
            if (!_updatingCropFields) crop.SetSize((int)v, crop.PendingRect.Height);
        });
        _cropHeight = Number(Strings.ImageHeight, crop.PendingRect.Height, 1, _document.BaseImage.Height, v =>
        {
            if (!_updatingCropFields) crop.SetSize(crop.PendingRect.Width, (int)v);
        });
        _properties.Children.Add(_cropWidth.View);
        _properties.Children.Add(Label("×"));
        _properties.Children.Add(_cropHeight.View);
        _properties.Children.Add(Label("px"));

        _properties.Children.Add(TextButton(Strings.ApplyCrop, () =>
        {
            crop.Apply();
            _canvas.FocusCanvas(); // la barra cambia con la herramienta
        }).Accent());
        _properties.Children.Add(TextButton(Strings.ResetCrop, crop.Reset));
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
        var button = new ColorButton(tooltip, ArgbColor.Parse(value, ArgbColor.Red), () => _settings.RecentColors);
        button.ColorChosen += c =>
        {
            _settings.AddRecentColor(c);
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

    private static ToggleButton Toggle(string glyph, string tooltip, bool value, Action<bool> onChange)
    {
        var toggle = new ToggleButton { Content = Icon(glyph), IsChecked = value, Padding = new Thickness(8, 6, 8, 6) };
        toggle.Tip(tooltip);
        toggle.Click += (_, _) => onChange(toggle.IsChecked == true);
        return toggle;
    }

    private Button MoreButton()
    {
        var more = new Button { Content = Icon("\uE712"), Padding = s_iconPadding };
        more.Tip(Strings.More);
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
        // RadioMenuFlyoutItem termina el proceso (0xC000027B).
        var themeItems = new List<(string Value, MenuFlyoutItem Item)>();
        foreach (var (value, text) in new[] { ("system", Strings.ThemeSystem), ("light", Strings.ThemeLight), ("dark", Strings.ThemeDark) })
        {
            var item = new MenuFlyoutItem { Text = $"{Strings.Theme}: {text}" };
            item.Click += (_, _) =>
            {
                _theme = value;
                ApplyTheme(this, _root, value);
            };
            themeItems.Add((value, item));
            menu.Items.Add(item);
        }
        menu.Opening += (_, _) =>
        {
            foreach (var (value, item) in themeItems)
            {
                item.Icon = _theme == value ? new FontIcon { Glyph = "\uE73E" } : null; // marca de verificación
            }
        };
        more.Flyout = menu;
        return more;
    }

    // ---------------------------------------------------------------- Imagen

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
    /// Cambiar tamaño: ancho y alto en píxeles o porcentaje, manteniendo la proporción.
    /// Las anotaciones, grosores y el recorte se escalan igual. Es un Flyout (verificado con AOT).
    /// </summary>
    private void ShowResize(FrameworkElement anchor)
    {
        var image = _document.BaseImage;
        int w0 = image.Width, h0 = image.Height;
        bool updating = false;
        var keep = new CheckBox { Content = Strings.KeepAspect, IsChecked = true };
        var width = new NumberInput(Strings.ImageWidth, w0, 1, 20000, 70);
        var height = new NumberInput(Strings.ImageHeight, h0, 1, 20000, 70);
        var percent = new NumberInput(Strings.Percent, 100, 1, 1000, 60);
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
        var apply = new Button { Content = Strings.Apply, HorizontalAlignment = HorizontalAlignment.Right }.Accent();
        apply.Click += (_, _) =>
        {
            int w = (int)width.Value, h = (int)height.Value;
            flyout.Hide();
            if (w == w0 && h == h0) return;
            if ((long)w * h > 400_000_000 || !RenderDevice.Fits(w, h))
            {
                ShowStatus(Strings.ResizeTooLarge(w, h));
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
        panel.Children.Add(Heading(Strings.ResizeImage.TrimEnd('…'), 14, AutomationHeadingLevel.Level1));
        panel.Children.Add(grid);
        panel.Children.Add(keep);
        panel.Children.Add(apply);
        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }

    private void Pin()
    {
        try
        {
            _host.Pin(_canvas.RenderOutput());
        }
        catch (Exception ex)
        {
            Log.Error("Editor: fallo al fijar", ex);
        }
    }

    private async Task ExtractTextAsync()
    {
        try
        {
            var image = _canvas.RenderOutput();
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

    private static StackPanel Labeled(string glyph, string text) => Horizontal(8, Icon(glyph), new TextBlock { Text = text });

    private static readonly Thickness s_iconPadding = new(8, 7, 8, 7);

    private Button IconButton(string glyph, string tooltip, Action onClick, bool small = false)
    {
        var button = new Button { Content = Icon(glyph, small ? 12 : 16), Padding = small ? new Thickness(7, 5, 7, 5) : s_iconPadding };
        button.Tip(tooltip);
        button.Click += (_, _) =>
        {
            onClick();
            ReturnFocus(button);
        };
        return button;
    }

    private Button SmallButton(string text, Action onClick)
    {
        var button = new Button { Content = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) =>
        {
            onClick();
            ReturnFocus(button);
        };
        button.Padding = new Thickness(8, 2, 8, 3);
        return button;
    }

    private static Border Separator() => new()
    {
        Width = 1,
        Margin = new Thickness(4, 6, 4, 6),
        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(60, 128, 128, 128)),
    };
}
