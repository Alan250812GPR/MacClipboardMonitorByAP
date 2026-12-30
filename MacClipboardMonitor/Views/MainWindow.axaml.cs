using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MacClipboardMonitor.Services;
using MacClipboardMonitor.ViewModels;
using SharpHook;
using SharpHook.Data;
using SharpHook.Native;

namespace MacClipboardMonitor.Views;

public partial class MainWindow : Window
{
    private readonly TaskPoolGlobalHook _globalHook;
    private readonly AppConfigService _config;

    private bool _isCtrlPressed;
    private bool _isCmdPressed;
    private bool _isShiftPressed;
    private bool _isAltPressed;

    // Atajo global actual (se recarga desde la configuración).
    private KeyCode _hotkeyCode = KeyCode.VcV;
    private bool _needCtrl = true;
    private bool _needCmd = true;
    private bool _needShift;
    private bool _needAlt;
    private bool _hotkeyLatched;

    // Constructor sin parámetros requerido por el cargador de XAML compilado.
    public MainWindow() : this(AppConfigService.Load())
    {
    }

    public MainWindow(AppConfigService config)
    {
        _config = config;

        InitializeComponent();

        // Teclado local en modo túnel: prioridad sobre el ListBox para navegar el historial.
        AddHandler(KeyDownEvent, OnPreviewKeyDownTunnel, RoutingStrategies.Tunnel);

        // Rueda del mouse en modo túnel: zoom de la vista previa antes del ScrollViewer.
        AddHandler(PointerWheelChangedEvent, OnPreviewWheelTunnel, RoutingStrategies.Tunnel);

        ReloadHotkeyConfig();
        CenterOnScreen();

        _globalHook = new TaskPoolGlobalHook();
        
        _globalHook.KeyPressed += OnGlobalKeyPressed;
        _globalHook.KeyReleased += OnGlobalKeyReleased;
        
        _globalHook.RunAsync();
    }

    // Recarga el atajo global desde la configuración persistida.
    public void ReloadHotkeyConfig()
    {
        var parts = (_config.HotkeyModifiers ?? string.Empty)
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        _needCtrl = parts.Contains("Control");
        _needCmd = parts.Contains("Meta");
        _needShift = parts.Contains("Shift");
        _needAlt = parts.Contains("Alt");

        // Nunca permitir un atajo sin modificadores.
        if (!_needCtrl && !_needCmd && !_needShift && !_needAlt)
        {
            _needCtrl = true;
            _needCmd = true;
        }

        // La tecla se guarda como letra (A-Z) o función (F1-F12): prefijo "Vc" del enum de SharpHook.
        _hotkeyCode = Enum.TryParse<KeyCode>($"Vc{_config.HotkeyKey}", ignoreCase: false, out var keyCode)
            ? keyCode
            : KeyCode.VcV;
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        BeginMoveDrag(e);
    }

    private void OnHideClick(object? sender, RoutedEventArgs e)
    {
        Hide();
    }

    // Centra la ventana en el monitor principal (área de trabajo).
    public void CenterOnScreen()
    {
        try
        {
            var screen = Screens.Primary;
            if (screen is null) return;

            var working = screen.WorkingArea;
            var scale = screen.Scaling;
            var widthPx = (int)(Width * scale);
            var heightPx = (int)(Height * scale);

            var x = working.X + (working.Width - widthPx) / 2;
            var y = working.Y + (working.Height - heightPx) / 2;
            Position = new Avalonia.PixelPoint(x, y);
            WindowStartupLocation = WindowStartupLocation.Manual;
        }
        catch
        {
            // Si falla, Avalonia mantiene la ubicación por defecto.
        }
    }

    // Compatibilidad: el tray/atajo siguen llamando este nombre.
    public void PositionNearCursor() => CenterOnScreen();

    // Clic derecho en una tarjeta: vista previa completa (exenta para encriptadas).
    private void OnCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(sender as Control);
        if (!point.Properties.IsRightButtonPressed) return;
        if (sender is not Border { DataContext: MacClipboardMonitor.Models.ClipboardItem item }) return;
        if (DataContext is not MainWindowViewModel vm) return;
        if (item.IsEncrypted) return; // exenta

        // Ejecutar comando de preview completa
        if (vm.OpenFullPreviewCommand.CanExecute(item))
        {
            vm.OpenFullPreviewCommand.Execute(item);
        }
        e.Handled = true;
    }

    // Doble clic en una tarjeta: oculta la ventana y pega directo en la app activa.
    private async void OnCardDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Border { DataContext: MacClipboardMonitor.Models.ClipboardItem item }) return;
        if (DataContext is not MainWindowViewModel vm) return;

        Hide();
        await vm.PasteItemAsync(item);
    }

    private bool MatchesModifiers() =>
        (!_needCtrl || _isCtrlPressed) &&
        (!_needCmd || _isCmdPressed) &&
        (!_needShift || _isShiftPressed) &&
        (!_needAlt || _isAltPressed);

    private void OnGlobalKeyPressed(object? sender, KeyboardHookEventArgs e)
    {
        if (e.Data.KeyCode == KeyCode.VcLeftControl || e.Data.KeyCode == KeyCode.VcRightControl) 
            _isCtrlPressed = true;

        if (e.Data.KeyCode == KeyCode.VcLeftMeta || e.Data.KeyCode == KeyCode.VcRightMeta) 
            _isCmdPressed = true;

        if (e.Data.KeyCode == KeyCode.VcLeftShift || e.Data.KeyCode == KeyCode.VcRightShift) 
            _isShiftPressed = true;

        if (e.Data.KeyCode == KeyCode.VcLeftAlt || e.Data.KeyCode == KeyCode.VcRightAlt) 
            _isAltPressed = true;
        
        if (e.Data.KeyCode == _hotkeyCode && MatchesModifiers())
        {
            // Ignorar repetición al mantener la tecla: solo el primer key-down alterna.
            if (_hotkeyLatched) return;
            _hotkeyLatched = true;

            Dispatcher.UIThread.Post(() =>
            {
                if (IsVisible)
                {
                    Hide();
                }
                else
                {
                    PositionNearCursor();
                    Show();
                    Activate();
                    (DataContext as MainWindowViewModel)?.RefreshPermissionState();
                }
            });
        }
    }

    private void OnGlobalKeyReleased(object? sender, KeyboardHookEventArgs e)
    {
        if (e.Data.KeyCode == KeyCode.VcLeftControl || e.Data.KeyCode == KeyCode.VcRightControl) 
            _isCtrlPressed = false;
            
        if (e.Data.KeyCode == KeyCode.VcLeftMeta || e.Data.KeyCode == KeyCode.VcRightMeta) 
            _isCmdPressed = false;

        if (e.Data.KeyCode == KeyCode.VcLeftShift || e.Data.KeyCode == KeyCode.VcRightShift) 
            _isShiftPressed = false;

        if (e.Data.KeyCode == KeyCode.VcLeftAlt || e.Data.KeyCode == KeyCode.VcRightAlt) 
            _isAltPressed = false;

        if (e.Data.KeyCode == _hotkeyCode)
            _hotkeyLatched = false;
    }
    
    // Navegación por teclado: ↑↓ mueven la selección, Enter copia, Esc cierra vistas u oculta.
    private void OnPreviewKeyDownTunnel(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;

        // El modal de permisos consume Esc y bloquea el resto de navegación.
        if (vm.IsWelcomeOpen)
        {
            if (e.Key == Key.Escape)
            {
                vm.IsWelcomeOpen = false; // solo cierra, no marca como visto
                e.Handled = true;
                return;
            }
            e.Handled = true; // mientras está abierto, bloquear historial
            return;
        }

        // Captura de un nuevo atajo global: consume la tecla antes que nada.
        if (vm.IsRecordingHotkey)
        {
            if (vm.TryCaptureHotkey(e.Key, e.KeyModifiers))
            {
                e.Handled = true;
                return;
            }
        }

        switch (e.Key)
        {
            case Key.Down:
                vm.NavigateHistory(1);
                e.Handled = true;
                break;

            case Key.Up:
                vm.NavigateHistory(-1);
                e.Handled = true;
                break;

            case Key.Enter:
                if (vm.SelectedItem is { } item)
                {
                    // Shift+Enter = solo copiar; Enter = pegar y ocultar (estilo Maccy).
                    if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                    {
                        _ = vm.CopyItemAsync(item);
                    }
                    else
                    {
                        Hide();
                        _ = vm.PasteItemAsync(item);
                    }
                }
                e.Handled = true;
                break;

            case Key.Escape:
                if (vm.IsTagDialogOpen)
                {
                    vm.CancelTagDialogCommand.Execute(null);
                }
                else if (vm.IsFullPreviewOpen)
                {
                    vm.CloseFullPreviewCommand.Execute(null);
                }
                else if (vm.IsImagePreviewOpen)
                {
                    vm.CloseImagePreview();
                }
                else if (vm.IsAskAiOpen)
                {
                    vm.CloseAskAi();
                }
                else if (vm.IsOrphanReviewOpen)
                {
                    vm.CloseOrphanReview();
                }
                else if (vm.IsSettingsOpen)
                {
                    vm.CloseSettings();
                }
                else
                {
                    Hide();
                }
                e.Handled = true;
                break;
        }
    }

    // Ctrl + rueda ajusta el zoom de la vista previa de imágenes (ambos overlays).
    private void OnPreviewWheelTunnel(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm) return;
        bool canZoom = vm.IsImagePreviewOpen || (vm.IsFullPreviewOpen && vm.FullPreviewItem?.IsImage == true);
        if (!canZoom) return;
        if ((e.KeyModifiers & KeyModifiers.Control) == 0) return;

        vm.ZoomPreview(e.Delta.Y);
        e.Handled = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _globalHook.Dispose();
        base.OnClosed(e);
    }
}
