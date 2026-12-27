using System.Diagnostics;
using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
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
/// Ventana del editor: órdenes en la barra de título, herramientas a la izquierda, barra de
/// propiedades contextual, lienzo y barra de estado sobre fondo Mica. La interfaz se construye en código: sin XAML ni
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

    private readonly EditorDocument _document;
    private readonly IEditorHost _host;
    // Copia propia de los ajustes del editor y cómo estaban al abrirlo: al cerrar se guarda solo lo que ha cambiado aquí.
    private readonly EditorSettings _settings, _openedSettings;
    private readonly string _openedTheme;
    private string _theme;
    private readonly EditorCanvas _canvas;
    private readonly Grid _root;
    private readonly PropertiesBar _properties;
    private readonly Dictionary<ToolKind, ToggleButton> _toolButtons = [];
    private readonly Button _undo, _redo, _zoomLabel;
    private readonly TextBlock _status, _cursorText, _sizeText, _titleText;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _statusTimer;
    private readonly StackPanel _savedActions;
    private readonly ToggleButton _frameButton;
    private string? _lastSavedPath;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _recoveryTimer;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _trimTimer;
    private int _recoveryVersion;

    public event Action? FirstDraw;

    /// <param name="isProject">Es un proyecto guardado: conserva su borde y su sombra, no toma los de las capturas nuevas.</param>
    /// <param name="isRecovered">Viene de un editor que se cerró de golpe: sus cambios están sin guardar desde el principio.</param>
    public EditorWindow(EditorDocument document, IEditorHost host, bool isProject = false, bool isRecovered = false)
    {
        _document = document;
        _host = host;
        _openedSettings = host.Settings.Editor.Clone();
        _settings = _openedSettings.Clone();
        _theme = _openedTheme = host.Settings.Theme;
        SystemBackdrop = new MicaBackdrop();

        var editor = _settings;
        _canvas = new EditorCanvas(document, kind => editor.StyleFor(kind));
        _properties = new PropertiesBar(_canvas, document, editor, DeleteSelection, ShowStatus);

        _root = new Grid().Rows(GridLength.Auto, Star, GridLength.Auto);

        // --- Barra de título, con las órdenes: Nueva y deshacer a la izquierda, lo que se hace con la imagen a la derecha.
        // La primera, como en la Herramienta Recortes.
        var newCapture = new Button { Content = Labeled("\uE710", Strings.NewCapture) };
        newCapture.Subtle().Tip(Strings.NewCaptureTip);
        newCapture.Click += (_, _) => NewCapture();
        _undo = CommandButton("\uE7A7", Strings.Undo, Undo).Subtle();
        _redo = CommandButton("\uE7A6", Strings.Redo, Redo).Subtle();
        var left = Horizontal(2, newCapture, Separator(), _undo, _redo);
        left.VerticalAlignment = VerticalAlignment.Center;

        var right = Horizontal(4);
        right.VerticalAlignment = VerticalAlignment.Center;
        _frameButton = new ToggleButton { Content = Icon("\uE81E"), Padding = IconPadding };
        _frameButton.Subtle().Tip(Strings.Frame);
        var frameFlyout = new Flyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        _frameButton.Click += (_, _) =>
        {
            _frameButton.IsChecked = !_document.State.Presentation.IsNone; // el estado lo marca el documento
            frameFlyout.Content = _properties.BuildFramePanel();
            frameFlyout.ShowAt(_frameButton);
        };
        right.Children.Add(_frameButton);
        right.Children.Add(DragButton());
        right.Children.Add(MoreButton());
        right.Children.Add(Separator());

        var save = new Button { Content = Labeled("\uE74E", Strings.Save) };
        save.Tip(Strings.SaveTip);
        save.Click += async (_, _) => await SaveAsync();
        right.Children.Add(save);
        var copy = new Button { Content = Labeled("\uE8C8", Strings.Copy) };
        copy.Accent().Tip(Strings.CopyTip);
        copy.Click += (_, _) => Copy();
        right.Children.Add(copy);
        _titleText = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center };
        _root.Children.Add(TitleBar(this, _titleText, left, right));

        // --- Herramientas, en vertical a la izquierda; se desplazan si la ventana es muy baja.
        // Con el teclado son una sola parada de Tab y se recorren con las flechas.
        var tools = new StackPanel
        {
            Spacing = 2,
            TabFocusNavigation = KeyboardNavigationMode.Once,
            XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled,
        };
        foreach (var (kind, glyph, tip, _) in ToolDefs)
        {
            var button = new ToggleButton
            {
                Content = kind == ToolKind.Counter ? CounterIcon() : Icon(glyph),
                Width = 36,
                Height = 34,
                Padding = new Thickness(0),
            };
            button.Subtle().Tip(tip());
            button.Click += (_, _) =>
            {
                SelectTool(kind);
                button.IsChecked = true; // pulsar la herramienta activa no la desmarca
                ReturnFocus(button);
            };
            _toolButtons[kind] = button;
            tools.Children.Add(button);
            if (kind is ToolKind.Select or ToolKind.Ellipse or ToolKind.Text or ToolKind.Spotlight) tools.Children.Add(ToolSeparator());
        }
        var toolsScroller = VerticalScroller(tools);
        toolsScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; // no cabe al lado de los botones
        var toolsCard = Card(toolsScroller, 4);
        toolsCard.VerticalAlignment = VerticalAlignment.Top;

        // --- Propiedades de la herramienta y, debajo, el lienzo
        var propertiesHost = HorizontalScroller(_properties.View);
        propertiesHost.Padding = new Thickness(4, 0, 4, 8);
        propertiesHost.MinHeight = 44;
        var canvasWell = Well(_canvas);
        Grid.SetRow(canvasWell, 1);
        var workspace = new Grid().Rows(GridLength.Auto, Star);
        workspace.Children.Add(propertiesHost);
        workspace.Children.Add(canvasWell);
        Grid.SetColumn(workspace, 1);

        var body = new Grid { Padding = new Thickness(8, 0, 8, 0), ColumnSpacing = 8 }.Columns(GridLength.Auto, Star);
        body.Children.Add(toolsCard);
        body.Children.Add(workspace);
        Grid.SetRow(body, 1);
        _root.Children.Add(body);

        // --- Barra de estado
        var statusBar = new Grid { Padding = new Thickness(14, 4, 8, 4), ColumnSpacing = 16 }
            .Columns(Star, GridLength.Auto, GridLength.Auto, GridLength.Auto, GridLength.Auto);
        _status = new TextBlock { FontSize = 12, Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        _cursorText = new TextBlock { FontSize = 12, Opacity = 0.7, MinWidth = 90, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        _sizeText = new TextBlock { FontSize = 12, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
        _zoomLabel = SmallButton("", () => _canvas.ZoomActual()).Subtle();
        _zoomLabel.MinWidth = 56;
        _zoomLabel.Tip(Strings.ZoomActual);
        // El zoom va aquí y no arriba: así todas las herramientas caben con el ancho mínimo de la ventana.
        var zoom = Horizontal(2,
            CommandButton("\uE71F", Strings.ZoomOut, () => _canvas.ZoomStep(-1), small: true).Subtle(),
            _zoomLabel,
            CommandButton("\uE8A3", Strings.ZoomIn, () => _canvas.ZoomStep(+1), small: true).Subtle(),
            CommandButton("\uE9A6", Strings.ZoomFit, () => _canvas.ZoomFit(), small: true).Subtle());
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
        Grid.SetRow(statusBar, 2);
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
        _canvas.SelectionChanged += () =>
        {
            _properties.ShowSelection();
            UpdateHint();
            AnnounceSelection();
        };
        _canvas.DocumentChanged += UpdateCommands;
        // Crear la imagen final gasta mucha memoria: se devuelve cuando ya no se está usando.
        _trimTimer = DispatcherQueue.CreateTimer();
        _trimTimer.Interval = TimeSpan.FromSeconds(3);
        _trimTimer.IsRepeating = false;
        _trimTimer.Tick += (_, _) =>
        {
            if (_saves.IsCompleted) _canvas.TrimMemory(); // si no, al terminar de guardar
        };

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
        _canvas.ColorPicked += _properties.OnColorPicked;
        _canvas.FirstDraw += () => FirstDraw?.Invoke();
        _canvas.OutputRendered += () => _trimTimer.Start();
        _canvas.GetTool<Tools.CropTool>(ToolKind.Crop).RectChanged += _properties.UpdateCropFields;

        _root.PreviewKeyDown += OnPreviewKeyDown;
        _root.PreviewKeyUp += (_, e) =>
        {
            if (e.Key == VirtualKey.Space) _canvas.SetSpaceDown(false);
        };
        AppWindow.Closing += OnClosing;
        Closed += (_, _) =>
        {
            Log.Info($"Editor: {_canvas.FrameStats}");
            _trimTimer.Stop();
            _recoveryTimer.Stop();
            _host.ClearRecovery();
            SaveEditorSettings();
        };

        if (editor.Presentation.ApplyByDefault && !isProject)
        {
            _document.History.Apply(_document.State.WithPresentation(editor.Presentation.ToPresentation()));
        }
        if (isRecovered) _host.SaveRecovery(_document); // si este editor también acaba mal, se vuelve a ofrecer
        else _savedState = _document.State; // así se ha abierto: todavía no hay nada que perder

        var startTool = editor.LastTool;
        _canvas.SetTool(startTool == ToolKind.Select ? ToolKind.Arrow : startTool);
        if (startTool == ToolKind.Select) _canvas.SetTool(ToolKind.Select);
        _canvas.ToolChanged += OnToolChanged; // después de elegir la inicial: la barra se monta una sola vez
        OnToolChanged();
        UpdateCommands();
        _root.Loaded += (_, _) => _canvas.FocusCanvas();
    }

    /// <summary>Tamaño inicial: la imagen al 100 % si cabe y, como mínimo, el ancho en el que se ven todos los botones.</summary>
    public void PlaceOnMonitor(PixelRect workArea, double scale)
    {
        var image = _document.BaseImage;
        var (x, y, w, h) = WindowPlacement.Center(workArea, image.Width + 110 * scale, image.Height + 180 * scale,
            minWidth: 1070 * scale, minHeight: 700 * scale);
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
        finally
        {
            _trimTimer.Start();
        }
    }

    // ---------------------------------------------------------------- Cerrar

    /// <summary>
    /// Lo último que se ha guardado o copiado. Se compara por referencia: los estados son inmutables y
    /// deshacer hasta aquí devuelve este mismo. Null si no se ha guardado nunca (una edición recuperada).
    /// </summary>
    private DocumentState? _savedState;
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
                if (!close)
                {
                    _host.CloseRefused(Hwnd);
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            Log.Error("Editor: no se pudo preguntar por los cambios sin guardar", ex);
            ShowStatus(ex.Message);
            _host.CloseRefused(Hwnd);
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
        var idle = new SolidColorBrush(Microsoft.UI.Colors.Transparent); // como los demás botones de la barra
        var hover = new SolidColorBrush(Windows.UI.Color.FromArgb(0x30, 0x80, 0x80, 0x80));
        var button = new Border
        {
            Child = Icon("\uE7C3"),
            Padding = new Thickness(8),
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
        _host.SaveSettings(s =>
        {
            s.Editor.MergeChanges(_openedSettings, _settings);
            if (_theme != _openedTheme) s.Theme = _theme;
        });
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
                break;
            case VirtualKey.Z:
                Undo();
                break;
            case VirtualKey.C:
                Copy();
                break;
            case VirtualKey.S when shift:
                _ = SaveAsAsync();
                break;
            case VirtualKey.S:
                _ = SaveAsync();
                break;
            case VirtualKey.A:
                _canvas.SelectAll();
                break;
            case VirtualKey.R:
                Orient(shift ? OrientationOp.RotateLeft : OrientationOp.RotateRight);
                break;
            case VirtualKey.O:
                _host.OpenFileDialog(Hwnd);
                break;
            case VirtualKey.N:
                NewCapture();
                break;
            case VirtualKey.Number0 or VirtualKey.NumberPad0:
                _canvas.ZoomFit();
                break;
            case VirtualKey.Number1 or VirtualKey.NumberPad1:
                _canvas.ZoomActual();
                break;
            case VirtualKey.Add or (VirtualKey)187: // '+' en el teclado principal
                _canvas.ZoomStep(+1);
                break;
            case VirtualKey.Subtract or (VirtualKey)189: // '-'
                _canvas.ZoomStep(-1);
                break;
            case VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down when !onControl:
                return _canvas.HandleKey(key, new Modifiers(shift, Ctrl: true, Alt: false));
            default:
                return false;
        }
        return true;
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
            SelectTool(kind);
            return true;
        }
        return false;
    }

    private void SelectTool(ToolKind kind)
    {
        if (kind == ToolKind.Eyedropper) _properties.ClearEyedropperTarget();
        _canvas.SetTool(kind);
    }

    // ---------------------------------------------------------------- Estado de la interfaz

    private void OnToolChanged()
    {
        foreach (var (kind, button) in _toolButtons) button.IsChecked = kind == _canvas.CurrentTool;
        _properties.Rebuild();
        UpdateHint();
    }

    private void UpdateCommands()
    {
        _undo.IsEnabled = _document.History.CanUndo;
        _redo.IsEnabled = _document.History.CanRedo;
        UpdateZoomLabel();
        var output = _document.PresentedBounds;
        _sizeText.Text = $"{output.Width} × {output.Height} px";
        Title = _titleText.Text = $"{Strings.EditorTitle} · {_document.BaseImage.Width} × {_document.BaseImage.Height}";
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
        if (_canvas.CurrentTool is ToolKind.Select or ToolKind.Text && _canvas.Selection.Count > 0) _properties.Rebuild();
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

    // ---------------------------------------------------------------- Menú

    private Button MoreButton()
    {
        var more = new Button { Content = Icon("\uE712"), Padding = IconPadding };
        more.Subtle().Tip(Strings.More);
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
        menu.Items.Add(MenuItem(Strings.ResizeImage, "\uE740", () => ResizeFlyout.Show(more, _document.BaseImage.Width, _document.BaseImage.Height, Resize)));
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
        _canvas.Commit(DocumentOperations.Orient(_document, op));
    }

    /// <summary>Las anotaciones, grosores y el recorte se escalan igual.</summary>
    private void Resize(int width, int height)
    {
        if ((long)width * height > PixelBuffer.MaxPixels || !RenderDevice.Fits(width, height))
        {
            ShowStatus(Strings.ResizeTooLarge(width, height));
            return;
        }
        _canvas.FinishPendingEdit();
        _canvas.Commit(DocumentOperations.Resize(_document, width, height));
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

    /// <summary>Línea horizontal entre grupos de herramientas.</summary>
    private static Border ToolSeparator()
    {
        var line = Divider();
        line.Margin = new Thickness(6, 3, 6, 3);
        return line;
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

    /// <summary>Botón que no se queda con el teclado al pulsarlo con el ratón.</summary>
    private Button ReturningFocus(Button button)
    {
        button.Click += (_, _) => ReturnFocus(button);
        return button;
    }

    private Button CommandButton(string glyph, string tooltip, Action onClick, bool small = false) => ReturningFocus(IconButton(glyph, tooltip, onClick, small));

    private Button SmallButton(string text, Action onClick)
    {
        var button = TextButton(text, onClick);
        button.FontSize = 12;
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Padding = new Thickness(8, 2, 8, 3);
        return ReturningFocus(button);
    }
}
