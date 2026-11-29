using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using MacClipboardMonitor.Data;
using MacClipboardMonitor.Repositories;
using MacClipboardMonitor.Services;
using MacClipboardMonitor.ViewModels;
using MacClipboardMonitor.Views;

namespace MacClipboardMonitor;

public partial class App : Application
{
    private TrayIcon? _trayIcon;
    private MainWindowViewModel? _viewModel;
    private AppDbContext? _dbContext;
    private MainWindow? _mainWindow;
    private NativeMenuItem? _pauseMenuItem;
    private NativeMenu? _trayMenu;
    private NativeMenuItem? _askAiMenuItem;
    private NativeMenuItem? _settingsMenuItem;
    private int _askAiInsertIndex = 2;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // Segunda barrera silenciosa por si el guard de Program fue sorteado (ej. design preview)
        try
        {
            var cur = MacClipboardMonitor.Services.AppVersion.Current;
            var cfgCheck = AppConfigService.Load();
            if (!string.IsNullOrWhiteSpace(cfgCheck.LatestVersion) &&
                MacClipboardMonitor.Services.AppVersion.TryParse(cfgCheck.LatestVersion, out var latest) &&
                MacClipboardMonitor.Services.AppVersion.Compare(cur, latest) < 0)
            {
                Environment.Exit(0);
            }
        }
        catch { Environment.Exit(0); }

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            AppPaths.EnsureInitialized();
            var config = AppConfigService.Load();
            _mainWindow = new MainWindow(config);

            _dbContext = new AppDbContext();
            var repository = new ClipboardRepository(_dbContext, config);
            var clipboardService = new PollingClipboardMonitorService(_mainWindow.Clipboard!);
            var pasteService = new MacPasteService();

            _viewModel = new MainWindowViewModel(clipboardService, repository, pasteService, config);
            _mainWindow.DataContext = _viewModel;
            _viewModel.OnViewInitialized(); // abrir modal de bienvenida si corresponde
            desktop.MainWindow = _mainWindow;

            // La ventana recarga el hook global cuando cambia el atajo desde Ajustes.
            _viewModel.HotkeyChanged += _mainWindow.ReloadHotkeyConfig;
            _viewModel.AskAiEnabledChanged += OnAskAiEnabledChanged;

            SetupTrayIcon(desktop, _mainWindow, _viewModel);

            AutoStartManager.Apply(config.LaunchAtLogin);

            desktop.Exit += (_, _) => ReleaseRuntime();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ReleaseRuntime()
    {
        try
        {
            if (_viewModel is not null)
            {
                _viewModel.AskAiEnabledChanged -= OnAskAiEnabledChanged;
                if (_mainWindow is not null)
                    _viewModel.HotkeyChanged -= _mainWindow.ReloadHotkeyConfig;
            }

            _viewModel?.Dispose();
            _viewModel = null;

            _dbContext?.Dispose();
            _dbContext = null;

            _trayIcon?.Dispose();
            _trayIcon = null;

            VersionGuard.Release();
        }
        catch
        {
            // Cierre: no impedir la salida.
        }
    }

    private void OnAskAiEnabledChanged()
    {
        if (_viewModel is null || _trayMenu is null || _askAiMenuItem is null)
            return;
        SyncAskAiTrayItem(_viewModel.IsAskAiEnabled);
    }

    private void SyncAskAiTrayItem(bool enabled)
    {
        if (_trayMenu is null || _askAiMenuItem is null) return;

        var contains = false;
        foreach (var item in _trayMenu.Items)
        {
            if (ReferenceEquals(item, _askAiMenuItem))
            {
                contains = true;
                break;
            }
        }

        if (enabled && !contains)
        {
            var index = Math.Min(_askAiInsertIndex, _trayMenu.Items.Count);
            _trayMenu.Items.Insert(index, _askAiMenuItem);
        }
        else if (!enabled && contains)
        {
            _trayMenu.Items.Remove(_askAiMenuItem);
        }
    }

    private void SetupTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, MainWindow window, MainWindowViewModel viewModel)
    {
        var toggleItem = new NativeMenuItem { Header = "Mostrar / Ocultar" };
        toggleItem.Click += (_, _) => ToggleWindow(window);

        _pauseMenuItem = new NativeMenuItem { Header = viewModel.IsPaused ? "Reanudar captura" : "Pausar captura" };
        _pauseMenuItem.Click += (_, _) =>
        {
            if (viewModel.TogglePauseCommand.CanExecute(null))
                viewModel.TogglePauseCommand.Execute(null);
            if (_pauseMenuItem is not null)
                _pauseMenuItem.Header = viewModel.IsPaused ? "Reanudar captura" : "Pausar captura";
        };

        _askAiMenuItem = new NativeMenuItem { Header = "Ask AI…" };
        _askAiMenuItem.Click += (_, _) =>
        {
            if (!viewModel.IsAskAiEnabled) return;
            if (!window.IsVisible)
            {
                window.PositionNearCursor();
                window.Show();
                window.Activate();
            }
            if (viewModel.OpenAskAiCommand.CanExecute(null))
                viewModel.OpenAskAiCommand.Execute(null);
        };

        _settingsMenuItem = new NativeMenuItem { Header = "Ajustes…" };
        _settingsMenuItem.Click += (_, _) =>
        {
            if (!window.IsVisible)
            {
                window.Show();
                window.Activate();
            }
            if (viewModel.OpenSettingsCommand.CanExecute(null))
                viewModel.OpenSettingsCommand.Execute(null);
        };

        var clearItem = new NativeMenuItem { Header = "Borrar historial" };
        clearItem.Click += (_, _) =>
        {
            if (viewModel.ClearHistoryCommand.CanExecute(null))
            {
                viewModel.ClearHistoryCommand.Execute(null);
            }
        };

        var quitItem = new NativeMenuItem { Header = "Salir" };
        quitItem.Click += (_, _) => desktop.Shutdown();

        _trayMenu = new NativeMenu();
        _trayMenu.Items.Add(toggleItem);
        _trayMenu.Items.Add(_pauseMenuItem);
        _askAiInsertIndex = 2;
        if (viewModel.IsAskAiEnabled)
            _trayMenu.Items.Add(_askAiMenuItem);
        _trayMenu.Items.Add(_settingsMenuItem);
        _trayMenu.Items.Add(new NativeMenuItemSeparator());
        _trayMenu.Items.Add(clearItem);
        _trayMenu.Items.Add(new NativeMenuItemSeparator());
        _trayMenu.Items.Add(quitItem);

        _trayIcon = new TrayIcon
        {
            ToolTipText = "MacClipboardMonitor",
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://MacClipboardMonitor/Assets/tray.png"))),
            Menu = _trayMenu,
            IsVisible = true
        };

        // Ícono de plantilla para que se adapte a la barra de menú clara/oscura en macOS.
        MacOSProperties.SetIsTemplateIcon(_trayIcon, true);

        _trayIcon.Clicked += (_, _) => ToggleWindow(window);
    }

    private void ToggleWindow(MainWindow window)
    {
        if (window.IsVisible)
        {
            window.Hide();
        }
        else
        {
            window.PositionNearCursor();
            window.Show();
            window.Activate();
            if (window.DataContext is MainWindowViewModel vm)
                vm.RefreshPermissionState();
        }
    }
}
