using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MacClipboardMonitor.Models;
using MacClipboardMonitor.Repositories;
using MacClipboardMonitor.Services;
using ReactiveUI;
using DynamicData;
using DynamicData.Binding;
using System.Windows.Input;

namespace MacClipboardMonitor.ViewModels;

public class MainWindowViewModel : ViewModelBase, IDisposable
{
    private readonly IClipboardMonitorService _clipboardService;
    private readonly IClipboardRepository _repository;
    private readonly IPasteService _pasteService;
    private readonly AgentBridgeFacade _agentBridge;
    private readonly SafeCacheCleanerService _safeCacheCleaner = new();
    private readonly OrphanedAppScannerService _orphanedAppScanner = new();
    private readonly IDisposable _clipboardSubscription;
    private readonly IDisposable _purgeSubscription;
    private readonly IDisposable? _filterSubscription;
    private readonly SourceList<ClipboardItem> _historyList = new SourceList<ClipboardItem>();
    private readonly Task _historyLoaded;
    private CancellationTokenSource? _askAiCts;
    private CancellationTokenSource? _cacheCleanCts;
    private CancellationTokenSource? _orphanScanCts;
    private bool _disposed;

    public ICommand ClearHistoryCommand { get; }
    public ICommand DeleteItemCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand OpenImagePreviewCommand { get; }
    public ICommand CloseImagePreviewCommand { get; }
    public ICommand OpenFullPreviewCommand { get; }
    public ICommand CloseFullPreviewCommand { get; }
    public ICommand OpenSettingsCommand { get; }
    public ICommand CloseSettingsCommand { get; }
    public ICommand OpenAskAiCommand { get; }
    public ICommand CloseAskAiCommand { get; }
    public ICommand RunAskAiCommand { get; }
    public ICommand CancelAskAiCommand { get; }
    public ICommand SelectCursorProviderCommand { get; }
    public ICommand SelectOpenCodeProviderCommand { get; }
    public ICommand StartRecordingCommand { get; }
    public ICommand RestoreDefaultHotkeyCommand { get; }
    public ICommand RequestEncryptCommand { get; }
    public ICommand ConfirmEncryptCommand { get; }
    public ICommand CancelTagDialogCommand { get; }
    public ICommand EditTagCommand { get; }
    public ICommand SaveTagCommand { get; }
    public ICommand TogglePinCommand { get; }
    public ICommand TogglePauseCommand { get; }
    public ICommand OpenAccessibilitySettingsCommand { get; }
    public ICommand VerifyPermissionCommand { get; }
    public ICommand SkipWelcomeCommand { get; }
    public ICommand CleanSafeCacheCommand { get; }
    public ICommand CancelCacheCleanCommand { get; }
    public ICommand ScanOrphanedAppsCommand { get; }
    public ICommand DeleteSelectedOrphansCommand { get; }
    public ICommand CancelOrphanScanCommand { get; }
    public ICommand CloseOrphanReviewCommand { get; }

    // Comparador estable: fijadas arriba, luego fecha DESC, id DESC
    private static readonly IComparer<ClipboardItem> HistoryComparer = Comparer<ClipboardItem>.Create((a, b) =>
    {
        int pin = b.IsPinned.CompareTo(a.IsPinned);
        if (pin != 0) return pin;
        int c = b.CreatedAt.CompareTo(a.CreatedAt);
        if (c != 0) return c;
        return b.Id.CompareTo(a.Id);
    });

    // Huella del último secreto copiado, para evitar que el monitor lo re-capture en texto plano.
    private string? _suppressedSecretFingerprint;

    // Texto de búsqueda para filtrar el historial.
    private string _searchText = string.Empty;

    public string SearchText
    {
        get => _searchText;
        set
        {
            this.RaiseAndSetIfChanged(ref _searchText, value);
            this.RaisePropertyChanged(nameof(HasSearchText));
        }
    }

    public bool HasSearchText => !string.IsNullOrWhiteSpace(SearchText);

    // Filtro por tipo: 0=Todos, 1=Texto, 2=Imágenes, 3=Archivos
    private int _typeFilter;

    public int TypeFilter
    {
        get => _typeFilter;
        set
        {
            if (_typeFilter == value) return;
            this.RaiseAndSetIfChanged(ref _typeFilter, value);
            this.RaisePropertyChanged(nameof(IsFilterAll));
            this.RaisePropertyChanged(nameof(IsFilterText));
            this.RaisePropertyChanged(nameof(IsFilterImages));
            this.RaisePropertyChanged(nameof(IsFilterFiles));
        }
    }

    public bool IsFilterAll => TypeFilter == 0;
    public bool IsFilterText => TypeFilter == 1;
    public bool IsFilterImages => TypeFilter == 2;
    public bool IsFilterFiles => TypeFilter == 3;

    public ICommand SetFilterAllCommand { get; }
    public ICommand SetFilterTextCommand { get; }
    public ICommand SetFilterImagesCommand { get; }
    public ICommand SetFilterFilesCommand { get; }

    private readonly ReadOnlyObservableCollection<ClipboardItem> _history;
    public ReadOnlyObservableCollection<ClipboardItem> History => _history;

    // Vista previa ampliada de imágenes.
    private bool _isImagePreviewOpen;

    public bool IsImagePreviewOpen
    {
        get => _isImagePreviewOpen;
        set => this.RaiseAndSetIfChanged(ref _isImagePreviewOpen, value);
    }

    private Bitmap? _previewBitmap;
    private Bitmap? _previewImageSource;

    public Bitmap? PreviewImageSource
    {
        get => _previewImageSource;
        private set => this.RaiseAndSetIfChanged(ref _previewImageSource, value);
    }

    private double _previewZoom = 1.0;

    public double PreviewZoom
    {
        get => _previewZoom;
        set => this.RaiseAndSetIfChanged(ref _previewZoom, Math.Clamp(value, 0.5, 4.0));
    }

    // Vista previa completa (clic derecho) — solo lectura, exenta para encriptadas.
    private bool _isFullPreviewOpen;

    public bool IsFullPreviewOpen
    {
        get => _isFullPreviewOpen;
        set => this.RaiseAndSetIfChanged(ref _isFullPreviewOpen, value);
    }

    private ClipboardItem? _fullPreviewItem;

    public ClipboardItem? FullPreviewItem
    {
        get => _fullPreviewItem;
        private set => this.RaiseAndSetIfChanged(ref _fullPreviewItem, value);
    }

    private string? _fullPreviewText;

    public string? FullPreviewText
    {
        get => _fullPreviewText;
        private set => this.RaiseAndSetIfChanged(ref _fullPreviewText, value);
    }

    private Bitmap? _fullPreviewBitmap;
    private Bitmap? _fullPreviewImageSource;

    public Bitmap? FullPreviewImageSource
    {
        get => _fullPreviewImageSource;
        private set => this.RaiseAndSetIfChanged(ref _fullPreviewImageSource, value);
    }

    // Diálogo de tag/título para encriptadas.
    private bool _isTagDialogOpen;

    public bool IsTagDialogOpen
    {
        get => _isTagDialogOpen;
        set => this.RaiseAndSetIfChanged(ref _isTagDialogOpen, value);
    }

    private string _pendingTag = string.Empty;

    public string PendingTag
    {
        get => _pendingTag;
        set => this.RaiseAndSetIfChanged(ref _pendingTag, value);
    }

    private ClipboardItem? _pendingEncryptItem;
    private ClipboardItem? _editingTagItem;
    public bool IsEditingTag => _editingTagItem != null;

    // Ajustes (atajo global configurable).
    private readonly AppConfigService _config;

    // Notifica a la ventana que debe recargar el atajo del hook global.
    public event Action? HotkeyChanged;

    private bool _isSettingsOpen;

    public bool IsSettingsOpen
    {
        get => _isSettingsOpen;
        set => this.RaiseAndSetIfChanged(ref _isSettingsOpen, value);
    }

    private bool _isMcpEnabled;

    public bool IsMcpEnabled
    {
        get => _isMcpEnabled;
        set
        {
            if (_isMcpEnabled == value) return;
            this.RaiseAndSetIfChanged(ref _isMcpEnabled, value);
            _config.McpEnabled = value;
            _config.Save();
        }
    }

    private bool _isPaused;

    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            if (_isPaused == value) return;
            this.RaiseAndSetIfChanged(ref _isPaused, value);
            _config.IsPaused = value;
            _config.Save();
            this.RaisePropertyChanged(nameof(PauseButtonText));
            this.RaisePropertyChanged(nameof(PauseButtonGlyph));
            this.RaisePropertyChanged(nameof(StatusSubtitle));
        }
    }

    public string PauseButtonText => IsPaused ? "Reanudar captura" : "Pausar captura";
    // ▶ = reanudar cuando está pausado; ⏸ = pausar cuando está capturando.
    public string PauseButtonGlyph => IsPaused ? "▶" : "⏸";
    public string StatusSubtitle => IsPaused ? "Captura pausada" : "Historial de copiado";

    private bool _launchAtLogin;

    public bool LaunchAtLogin
    {
        get => _launchAtLogin;
        set
        {
            if (_launchAtLogin == value) return;
            this.RaiseAndSetIfChanged(ref _launchAtLogin, value);
            _config.LaunchAtLogin = value;
            _config.Save();
            AutoStartManager.Apply(value);
        }
    }

    private decimal _maxItems;

    public decimal MaxItems
    {
        get => _maxItems;
        set
        {
            var clamped = Math.Clamp((int)value, 50, 2000);
            if (_maxItems == clamped) return;
            this.RaiseAndSetIfChanged(ref _maxItems, clamped);
            _config.MaxItems = clamped;
            _config.Save();
        }
    }

    private decimal _textRetentionHours;

    public decimal TextRetentionHours
    {
        get => _textRetentionHours;
        set
        {
            var clamped = Math.Max(0, (int)value);
            if (_textRetentionHours == clamped) return;
            this.RaiseAndSetIfChanged(ref _textRetentionHours, clamped);
            _config.TextRetentionHours = clamped;
            _config.Save();
        }
    }

    private decimal _imageRetentionHours;

    public decimal ImageRetentionHours
    {
        get => _imageRetentionHours;
        set
        {
            var clamped = Math.Max(0, (int)value);
            if (_imageRetentionHours == clamped) return;
            this.RaiseAndSetIfChanged(ref _imageRetentionHours, clamped);
            _config.ImageRetentionHours = clamped;
            _config.Save();
        }
    }

    private decimal _fileRetentionHours;

    public decimal FileRetentionHours
    {
        get => _fileRetentionHours;
        set
        {
            var clamped = Math.Max(0, (int)value);
            if (_fileRetentionHours == clamped) return;
            this.RaiseAndSetIfChanged(ref _fileRetentionHours, clamped);
            _config.FileRetentionHours = clamped;
            _config.Save();
        }
    }

    private string _ignoreApps = string.Empty;

    public string IgnoreApps
    {
        get => _ignoreApps;
        set
        {
            value ??= string.Empty;
            if (_ignoreApps == value) return;
            this.RaiseAndSetIfChanged(ref _ignoreApps, value);
            _config.IgnoreApps = _ignoreApps;
            _config.Save();
        }
    }

    public string AppVersionDisplay => $"Versión {AppVersion.CurrentString}";

    // Ask AI: opt-in. Si está off, se ocultan botón ✦ y menú tray.
    private bool _isAskAiEnabled;
    public bool IsAskAiEnabled
    {
        get => _isAskAiEnabled;
        set
        {
            if (_isAskAiEnabled == value) return;
            this.RaiseAndSetIfChanged(ref _isAskAiEnabled, value);
            _config.AskAiEnabled = value;
            _config.Save();
            if (!value)
                CloseAskAi();
            AskAiEnabledChanged?.Invoke();
        }
    }

    public event Action? AskAiEnabledChanged;

    // Ask AI overlay
    private bool _isAskAiOpen;
    public bool IsAskAiOpen
    {
        get => _isAskAiOpen;
        set => this.RaiseAndSetIfChanged(ref _isAskAiOpen, value);
    }

    private string _askAiPrompt = string.Empty;
    public string AskAiPrompt
    {
        get => _askAiPrompt;
        set
        {
            this.RaiseAndSetIfChanged(ref _askAiPrompt, value ?? string.Empty);
            this.RaisePropertyChanged(nameof(CanRunAskAi));
        }
    }

    private string _askAiProviderName = "Cursor";
    public string AskAiProviderName
    {
        get => _askAiProviderName;
        set
        {
            var normalized = string.Equals(value, "OpenCode", StringComparison.OrdinalIgnoreCase)
                ? "OpenCode"
                : "Cursor";
            if (_askAiProviderName == normalized) return;
            this.RaiseAndSetIfChanged(ref _askAiProviderName, normalized);
            _config.AgentProvider = normalized;
            _config.Save();
            this.RaisePropertyChanged(nameof(IsAskAiCursor));
            this.RaisePropertyChanged(nameof(IsAskAiOpenCode));
        }
    }

    public bool IsAskAiCursor
    {
        get => AskAiProviderName == "Cursor";
        set { if (value) AskAiProviderName = "Cursor"; }
    }

    public bool IsAskAiOpenCode
    {
        get => AskAiProviderName == "OpenCode";
        set { if (value) AskAiProviderName = "OpenCode"; }
    }

    private string _askAiCwd = string.Empty;
    public string AskAiCwd
    {
        get => _askAiCwd;
        set
        {
            value ??= string.Empty;
            if (_askAiCwd == value) return;
            this.RaiseAndSetIfChanged(ref _askAiCwd, value);
            _config.AgentWorkingDirectory = value;
            _config.Save();
        }
    }

    private string _askAiStatus = "Escribe un prompt y pulsa Enviar. El resultado se copia al historial.";
    public string AskAiStatus
    {
        get => _askAiStatus;
        set => this.RaiseAndSetIfChanged(ref _askAiStatus, value ?? string.Empty);
    }

    private bool _isAskAiRunning;
    public bool IsAskAiRunning
    {
        get => _isAskAiRunning;
        private set
        {
            if (_isAskAiRunning == value) return;
            this.RaiseAndSetIfChanged(ref _isAskAiRunning, value);
            this.RaisePropertyChanged(nameof(CanRunAskAi));
        }
    }

    public bool CanRunAskAi => !IsAskAiRunning && !string.IsNullOrWhiteSpace(AskAiPrompt);

    private string _cursorApiKey = string.Empty;
    public string CursorApiKey
    {
        get => _cursorApiKey;
        set
        {
            value ??= string.Empty;
            if (_cursorApiKey == value) return;
            this.RaiseAndSetIfChanged(ref _cursorApiKey, value);
            _config.CursorApiKey = value;
            _config.Save();
        }
    }

    private string _openCodeExecutable = "opencode";
    public string OpenCodeExecutable
    {
        get => _openCodeExecutable;
        set
        {
            value = string.IsNullOrWhiteSpace(value) ? "opencode" : value.Trim();
            if (_openCodeExecutable == value) return;
            this.RaiseAndSetIfChanged(ref _openCodeExecutable, value);
            _config.OpenCodeExecutable = value;
            _config.Save();
        }
    }

    private bool _isCacheCleaning;
    public bool IsCacheCleaning
    {
        get => _isCacheCleaning;
        private set
        {
            if (_isCacheCleaning == value) return;
            this.RaiseAndSetIfChanged(ref _isCacheCleaning, value);
            this.RaisePropertyChanged(nameof(CanCleanSafeCache));
            this.RaisePropertyChanged(nameof(CanScanOrphanedApps));
        }
    }

    public bool CanCleanSafeCache => !IsCacheCleaning && !IsOrphanScanRunning && !IsOrphanDeleting;

    public ObservableCollection<OrphanedAppGroup> OrphanGroups { get; } = new();

    private bool _isOrphanReviewOpen;
    public bool IsOrphanReviewOpen
    {
        get => _isOrphanReviewOpen;
        set => this.RaiseAndSetIfChanged(ref _isOrphanReviewOpen, value);
    }

    private bool _isOrphanScanRunning;
    public bool IsOrphanScanRunning
    {
        get => _isOrphanScanRunning;
        private set
        {
            if (_isOrphanScanRunning == value) return;
            this.RaiseAndSetIfChanged(ref _isOrphanScanRunning, value);
            RaiseOrphanUiState();
        }
    }

    private bool _isOrphanDeleting;
    public bool IsOrphanDeleting
    {
        get => _isOrphanDeleting;
        private set
        {
            if (_isOrphanDeleting == value) return;
            this.RaiseAndSetIfChanged(ref _isOrphanDeleting, value);
            RaiseOrphanUiState();
        }
    }

    public bool CanScanOrphanedApps => !IsOrphanScanRunning && !IsOrphanDeleting && !IsCacheCleaning;
    public bool CanDeleteSelectedOrphans =>
        !IsOrphanScanRunning && !IsOrphanDeleting && OrphanGroups.Any(g => g.IsSelected);
    public bool HasOrphanGroups => OrphanGroups.Count > 0;

    private string _orphanScanStatus = "Detecta carpetas y preferencias de apps que ya no están instaladas.";
    public string OrphanScanStatus
    {
        get => _orphanScanStatus;
        private set => this.RaiseAndSetIfChanged(ref _orphanScanStatus, value ?? string.Empty);
    }

    private string _orphanFreedDisplay = "—";
    public string OrphanFreedDisplay
    {
        get => _orphanFreedDisplay;
        private set => this.RaiseAndSetIfChanged(ref _orphanFreedDisplay, value ?? "—");
    }

    private double _cacheCleanProgress;
    public double CacheCleanProgress
    {
        get => _cacheCleanProgress;
        private set => this.RaiseAndSetIfChanged(ref _cacheCleanProgress, value);
    }

    private string _cacheCleanStatus = "Libera cachés, logs y temporales antiguos del usuario.";
    public string CacheCleanStatus
    {
        get => _cacheCleanStatus;
        private set => this.RaiseAndSetIfChanged(ref _cacheCleanStatus, value ?? string.Empty);
    }

    private string _cacheCleanFreedDisplay = "—";
    public string CacheCleanFreedDisplay
    {
        get => _cacheCleanFreedDisplay;
        private set => this.RaiseAndSetIfChanged(ref _cacheCleanFreedDisplay, value ?? "—");
    }

    private string _cacheCleanDetail = string.Empty;
    public string CacheCleanDetail
    {
        get => _cacheCleanDetail;
        private set => this.RaiseAndSetIfChanged(ref _cacheCleanDetail, value ?? string.Empty);
    }

    private bool _isRecordingHotkey;

    public bool IsRecordingHotkey
    {
        get => _isRecordingHotkey;
        private set
        {
            if (this.RaiseAndSetIfChanged(ref _isRecordingHotkey, value))
            {
                this.RaisePropertyChanged(nameof(RecordButtonText));
            }
        }
    }

    public string HotkeyDisplay => FormatHotkey(_config.HotkeyModifiers, _config.HotkeyKey);

    public string RecordButtonText => IsRecordingHotkey ? "Presiona la combinación..." : "Cambiar atajo";

    // Evita que el cambio de selección por teclado dispare el copiado automático.
    private bool _suppressCopyOnSelect;

    private ClipboardItem? _selectedItem;

    public ClipboardItem? SelectedItem
    {
        get => _selectedItem;
        set
        {
            this.RaiseAndSetIfChanged(ref _selectedItem, value);
            if (value != null && !_suppressCopyOnSelect)
            {
                OnItemSelected(value);
            }
        }
    }

    public MainWindowViewModel(IClipboardMonitorService clipboardService, IClipboardRepository repository,
        IPasteService pasteService, AppConfigService config)
    {
        _clipboardService = clipboardService;
        _repository = repository;
        _pasteService = pasteService;
        _config = config;
        _agentBridge = new AgentBridgeFacade(config);
        _isMcpEnabled = config.McpEnabled;
        _isAskAiEnabled = config.AskAiEnabled;
        _isPaused = config.IsPaused;
        _launchAtLogin = config.LaunchAtLogin;
        _maxItems = config.MaxItems;
        _textRetentionHours = config.TextRetentionHours;
        _imageRetentionHours = config.ImageRetentionHours;
        _fileRetentionHours = config.FileRetentionHours;
        _ignoreApps = config.IgnoreApps;
        _askAiProviderName = config.ResolveAgentProvider() == AgentProvider.OpenCode ? "OpenCode" : "Cursor";
        _askAiCwd = config.AgentWorkingDirectory ?? string.Empty;
        _cursorApiKey = config.CursorApiKey ?? string.Empty;
        _openCodeExecutable = string.IsNullOrWhiteSpace(config.OpenCodeExecutable) ? "opencode" : config.OpenCodeExecutable;

        SetFilterAllCommand = ReactiveCommand.Create(() => TypeFilter = 0);
        SetFilterTextCommand = ReactiveCommand.Create(() => TypeFilter = 1);
        SetFilterImagesCommand = ReactiveCommand.Create(() => TypeFilter = 2);
        SetFilterFilesCommand = ReactiveCommand.Create(() => TypeFilter = 3);

        // Filtro de búsqueda + tipo: se recalcula al escribir (debounce 250 ms) o cambiar tipo.
        var filterPredicate = this.WhenAnyValue(x => x.SearchText, x => x.TypeFilter)
            .Throttle(TimeSpan.FromMilliseconds(250), RxApp.MainThreadScheduler)
            .Select(t => BuildFilter(t.Item1, t.Item2))
            .StartWith(BuildFilter(string.Empty, 0));

        _filterSubscription = _historyList.Connect()
            .AutoRefresh(x => x.CreatedAt)
            .AutoRefresh(x => x.EncryptedTag)
            .AutoRefresh(x => x.IsEncrypted)
            .AutoRefresh(x => x.IsPinned)
            .Sort(HistoryComparer)
            .Filter(filterPredicate)
            .ObserveOn(RxApp.MainThreadScheduler)
            .Bind(out _history)
            .Subscribe();

        _historyLoaded = LoadHistoryAsync();

        ClearSearchCommand = ReactiveCommand.Create(() => SearchText = string.Empty);

        OpenImagePreviewCommand = ReactiveCommand.Create<ClipboardItem>(OpenImagePreview);
        CloseImagePreviewCommand = ReactiveCommand.Create(CloseImagePreview);

        OpenFullPreviewCommand = ReactiveCommand.Create<ClipboardItem>(OpenFullPreview);
        CloseFullPreviewCommand = ReactiveCommand.Create(CloseFullPreview);

        OpenSettingsCommand = ReactiveCommand.Create(() => IsSettingsOpen = true);
        CloseSettingsCommand = ReactiveCommand.Create(CloseSettings);
        OpenAskAiCommand = ReactiveCommand.Create(OpenAskAi);
        CloseAskAiCommand = ReactiveCommand.Create(CloseAskAi);
        RunAskAiCommand = ReactiveCommand.CreateFromTask(RunAskAiAsync);
        CancelAskAiCommand = ReactiveCommand.Create(CancelAskAi);
        SelectCursorProviderCommand = ReactiveCommand.Create(() => AskAiProviderName = "Cursor");
        SelectOpenCodeProviderCommand = ReactiveCommand.Create(() => AskAiProviderName = "OpenCode");
        StartRecordingCommand = ReactiveCommand.Create(() => IsRecordingHotkey = true);
        RestoreDefaultHotkeyCommand = ReactiveCommand.Create(RestoreDefaultHotkey);
        TogglePauseCommand = ReactiveCommand.Create(() => IsPaused = !IsPaused);
        TogglePinCommand = ReactiveCommand.CreateFromTask<ClipboardItem>(TogglePinAsync);

        OpenAccessibilitySettingsCommand = ReactiveCommand.Create(AccessibilityPermissionService.OpenSettings);
        VerifyPermissionCommand = ReactiveCommand.CreateFromTask(VerifyPermissionAsync);
        SkipWelcomeCommand = ReactiveCommand.Create(SkipWelcome);
        CleanSafeCacheCommand = ReactiveCommand.CreateFromTask(CleanSafeCacheAsync);
        CancelCacheCleanCommand = ReactiveCommand.Create(CancelCacheClean);
        ScanOrphanedAppsCommand = ReactiveCommand.CreateFromTask(ScanOrphanedAppsAsync);
        DeleteSelectedOrphansCommand = ReactiveCommand.CreateFromTask(DeleteSelectedOrphansAsync);
        CancelOrphanScanCommand = ReactiveCommand.Create(CancelOrphanScan);
        CloseOrphanReviewCommand = ReactiveCommand.Create(CloseOrphanReview);

        RequestEncryptCommand = ReactiveCommand.Create<ClipboardItem>(RequestEncrypt);
        ConfirmEncryptCommand = ReactiveCommand.CreateFromTask(ConfirmEncryptAsync);
        CancelTagDialogCommand = ReactiveCommand.Create(CloseTagDialog);
        EditTagCommand = ReactiveCommand.Create<ClipboardItem>(EditTag);
        SaveTagCommand = ReactiveCommand.CreateFromTask(SaveTagAsync);

        DeleteItemCommand = ReactiveCommand.CreateFromTask<ClipboardItem>(async item =>
        {
            if (item == null) return;
            await _repository.DeleteItemAsync(item.Id);
            RemoveFromHistory(item);
        });

        ClearHistoryCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            await _repository.ClearAllAsync();
            var kept = _historyList.Items.Where(x => x.IsEncrypted || x.IsPinned).ToList();
            foreach (var item in _historyList.Items.Where(x => !x.IsEncrypted && !x.IsPinned).ToList())
                item.DisposeImage();

            _historyList.Edit(inner =>
            {
                inner.Clear();
                inner.AddRange(kept);
            });
        });

        // Concat serializa el procesamiento y el try/catch evita excepciones no observadas.
        _clipboardSubscription = _clipboardService.ClipboardChanged
            .Select(capture => Observable.FromAsync(async () =>
            {
                await _historyLoaded;
                await Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    try
                    {
                        if (IsPaused) return;
                        var frontApp = FrontmostAppService.TryGetFrontmostAppName();
                        if (_config.IsAppIgnored(frontApp)) return;
                        await ProcessCaptureAsync(capture);
                    }
                    catch
                    {
                        // Fallos de persistencia no deben romper la suscripción.
                    }
                });
            }))
            .Concat()
            .Subscribe(_ => { }, _ => { });

        // Limpieza periódica: elimina lo caducado de memoria y de la DB.
        _purgeSubscription = Observable.Interval(TimeSpan.FromMinutes(1))
            .Select(_ => Observable.FromAsync(async () =>
            {
                await Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    try
                    {
                        await PurgeExpiredLocalAndDbAsync();
                    }
                    catch
                    {
                        // Fallos de persistencia no deben romper la suscripción.
                    }
                });
            }))
            .Concat()
            .Subscribe(_ => { }, _ => { });
    }

    private async Task LoadHistoryAsync()
    {
        try
        {
            var items = await _repository.GetRecentItemsAsync(_config.MaxItems);
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                _historyList.Edit(inner =>
                {
                    inner.Clear();
                    inner.AddRange(items);
                });
            });
        }
        catch
        {
            // Si la DB falla al arrancar, el historial queda vacío.
        }
    }

    private async Task ProcessCaptureAsync(ClipboardCapture capture)
    {
        // Supresión de re-captura: si acabamos de copiar un secreto descifrado,
        // no lo volvemos a guardar como texto plano.
        if (capture.Type == ClipboardItemType.Texto && _suppressedSecretFingerprint is not null)
        {
            var suppressed = _suppressedSecretFingerprint;
            _suppressedSecretFingerprint = null;

            if (HashText(capture.Text ?? string.Empty) == suppressed) return;
        }

        var filePaths = capture.FilePaths is null
            ? null
            : ClipboardCapture.JoinFilePaths(capture.FilePaths);
        if (string.IsNullOrEmpty(filePaths)) filePaths = null;

        var newItem = new ClipboardItem
        {
            Type = capture.Type,
            Content = capture.Text ?? string.Empty,
            ImageBytes = capture.ImageBytes,
            ImageHash = capture.ImageHash,
            FilePaths = filePaths,
            CreatedAt = DateTime.Now
        };

        // 1. DUPLICADOS en memoria → mover al tope (LIFO)
        var existing = FindDuplicateInMemory(newItem);
        if (existing != null)
        {
            existing.CreatedAt = DateTime.Now;
            await _repository.TouchAsync(existing.Id);
            return;
        }

        // 2. Persistimos: el repositorio devuelve el ítem nuevo o el existente tras Touch.
        var persisted = await _repository.AddItemAsync(newItem);

        var inMemory = persisted.Id != 0
            ? _historyList.Items.FirstOrDefault(x => x.Id == persisted.Id)
            : null;
        if (inMemory != null)
        {
            inMemory.CreatedAt = persisted.CreatedAt;
            return;
        }

        // 3. Mostramos en la UI — el Sort por CreatedAt descendente garantiza LIFO
        _historyList.Add(persisted);
        TrimHistory();
    }

    private ClipboardItem? FindDuplicateInMemory(ClipboardItem newItem) =>
        newItem.Type switch
        {
            ClipboardItemType.Texto =>
                _historyList.Items.FirstOrDefault(x => x.Type == ClipboardItemType.Texto &&
                                                       string.Equals(x.Content, newItem.Content,
                                                           StringComparison.OrdinalIgnoreCase)),
            ClipboardItemType.Imagen =>
                !string.IsNullOrEmpty(newItem.ImageHash)
                    ? _historyList.Items.FirstOrDefault(x =>
                        x.Type == ClipboardItemType.Imagen && x.ImageHash == newItem.ImageHash)
                    : null,
            ClipboardItemType.Archivo =>
                !string.IsNullOrEmpty(newItem.FilePaths)
                    ? _historyList.Items.FirstOrDefault(x =>
                        x.Type == ClipboardItemType.Archivo && x.FilePaths == newItem.FilePaths)
                    : null,
            _ => null
        };

    private void TrimHistory()
    {
        if (_historyList.Count <= _config.MaxItems) return;

        var oldest = _historyList.Items
            .Where(x => !x.IsEncrypted && !x.IsPinned)
            .OrderBy(x => x.CreatedAt)
            .FirstOrDefault();
        if (oldest != null)
            RemoveFromHistory(oldest);
    }

    private void RemoveFromHistory(ClipboardItem item)
    {
        _historyList.Remove(item);
        item.DisposeImage();
    }

    private async Task PurgeExpiredLocalAndDbAsync()
    {
        var now = DateTime.Now;
        var textHours = _config.TextRetentionHours;
        var imageHours = _config.ImageRetentionHours;
        var fileHours = _config.FileRetentionHours;

        var expired = _historyList.Items
            .Where(x => !x.IsEncrypted && !x.IsPinned && IsExpired(x, now, textHours, imageHours, fileHours))
            .ToList();

        foreach (var item in expired)
        {
            RemoveFromHistory(item);
        }

        await _repository.PurgeExpiredAsync();
    }

    private static bool IsExpired(ClipboardItem item, DateTime now, int textHours, int imageHours, int fileHours)
    {
        return item.Type switch
        {
            ClipboardItemType.Texto => textHours > 0 && item.CreatedAt < now.AddHours(-textHours),
            ClipboardItemType.Imagen => imageHours > 0 && item.CreatedAt < now.AddHours(-imageHours),
            ClipboardItemType.Archivo => fileHours > 0 && item.CreatedAt < now.AddHours(-fileHours),
            _ => false
        };
    }

    private async Task TogglePinAsync(ClipboardItem item)
    {
        if (item is null) return;
        item.IsPinned = !item.IsPinned;
        await _repository.SetPinnedAsync(item.Id, item.IsPinned);
    }

    private void OnItemSelected(ClipboardItem item)
    {
        _ = CopyItemAsync(item);
        PromoteItemToTop(item);
        SelectedItem = null;
    }

    // Mueve el item al tope del historial (último arriba) y actualiza BD.
    // Con Sort reactivo, basta actualizar CreatedAt para que el item se reordene vía PropertyChanged.
    private void PromoteItemToTop(ClipboardItem item)
    {
        if (item is null) return;

        var existing = _historyList.Items.FirstOrDefault(x => x.Id == item.Id) ??
                       (_historyList.Items.Contains(item) ? item : null);
        if (existing is null) return;

        existing.CreatedAt = DateTime.Now;
        _ = _repository.TouchAsync(existing.Id);
    }

    // Copia el elemento al portapapeles según su tipo (sin alterar la selección).
    public async Task CopyItemAsync(ClipboardItem item)
    {
        try
        {
            switch (item.Type)
            {
                case ClipboardItemType.Texto:
                    if (item.IsEncrypted)
                    {
                        // Descifra al vuelo y evita que el monitor re-capture el secreto.
                        var plain = Decrypt(item.CipherText);
                        if (plain is null) return;

                        await _clipboardService.SetTextAsync(plain);
                        _suppressedSecretFingerprint = HashText(plain);
                    }
                    else
                    {
                        await _clipboardService.SetTextAsync(item.Content);
                    }

                    break;

                case ClipboardItemType.Imagen:
                    if (item.ImageBytes is { Length: > 0 })
                    {
                        await _clipboardService.SetImageAsync(item.ImageBytes);
                    }

                    break;

                case ClipboardItemType.Archivo:
                    if (item.FileList.Count > 0)
                    {
                        await _clipboardService.SetFilesAsync(item.FileList);
                    }

                    break;
            }
        }
        catch
        {
            // Fallo al escribir el portapapeles: no alterar el historial.
        }
    }

    // Encripta una entrada de texto: el contenido queda solo en CipherText.
    private async Task EncryptItemAsync(ClipboardItem item)
    {
        if (item is null || !item.IsText || item.IsEncrypted) return;
        if (string.IsNullOrEmpty(item.Content)) return;

        var cipher = EncryptionService.Encrypt(item.Content);
        if (cipher is null) return;

        item.CipherText = cipher;
        item.Content = string.Empty;
        item.IsEncrypted = true;
        // Si viene de diálogo con tag, ya está asignado; si no, queda sin tag (EncryptedDisplay mostrará ••••••••)
        await _repository.MarkEncryptedAsync(item);
    }

    // Solicita encriptar: abre diálogo para tag/título.
    private void RequestEncrypt(ClipboardItem item)
    {
        if (item is null || !item.IsText || item.IsEncrypted) return;
        _pendingEncryptItem = item;
        _editingTagItem = null;
        PendingTag = string.Empty;
        this.RaisePropertyChanged(nameof(IsEditingTag));
        IsTagDialogOpen = true;
    }

    // Edita el tag de una entrada ya encriptada.
    private void EditTag(ClipboardItem item)
    {
        if (item is null || !item.IsEncrypted) return;
        _editingTagItem = item;
        _pendingEncryptItem = null;
        PendingTag = item.EncryptedTag ?? string.Empty;
        this.RaisePropertyChanged(nameof(IsEditingTag));
        IsTagDialogOpen = true;
    }

    private void CloseTagDialog()
    {
        IsTagDialogOpen = false;
        PendingTag = string.Empty;
        _pendingEncryptItem = null;
        _editingTagItem = null;
        this.RaisePropertyChanged(nameof(IsEditingTag));
    }

    private async Task ConfirmEncryptAsync()
    {
        if (_pendingEncryptItem is null) return;
        var item = _pendingEncryptItem;
        item.EncryptedTag = string.IsNullOrWhiteSpace(PendingTag) ? null : PendingTag.Trim();
        await EncryptItemAsync(item);
        CloseTagDialog();
    }

    private async Task SaveTagAsync()
    {
        if (_editingTagItem is null) return;
        var tag = string.IsNullOrWhiteSpace(PendingTag) ? null : PendingTag.Trim();
        _editingTagItem.EncryptedTag = tag;
        await _repository.UpdateEncryptedTagAsync(_editingTagItem.Id, tag);
        CloseTagDialog();
    }

    private static string? Decrypt(string? cipherText)
    {
        if (string.IsNullOrEmpty(cipherText)) return null;
        try
        {
            return EncryptionService.Decrypt(cipherText);
        }
        catch
        {
            return null;
        }
    }

    private static string HashText(string text) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));

    // Indica si falta el permiso de Accesibilidad (afecta al atajo global y al pegado directo).
    public bool IsAccessibilityPermissionMissing => !AccessibilityPermissionService.IsTrusted();

    // Banner recordatorio si falta el permiso (binding existente ShowPasteWarning delega aquí).
    public bool ShowPasteWarning => IsAccessibilityPermissionMissing;

    // Modal de bienvenida: visible el primer arranque si no se ha concedido el permiso.
    private bool _isWelcomeOpen;

    public bool IsWelcomeOpen
    {
        get => _isWelcomeOpen;
        set => this.RaiseAndSetIfChanged(ref _isWelcomeOpen, value);
    }

    // Copia el elemento y envía Cmd+V a la app activa (la ventana debe ocultarse antes).
    public async Task PasteItemAsync(ClipboardItem item)
    {
        if (item is null) return;

        await CopyItemAsync(item);
        PromoteItemToTop(item);

        // Margen para que la copia llegue al portapapeles antes de simular Cmd+V.
        await Task.Delay(100);
        await _pasteService.PasteToActiveAppAsync();
    }

    // Abre la vista previa ampliada de una imagen (zoom inicial 1x).
    private void OpenImagePreview(ClipboardItem item)
    {
        if (!item.IsImage || item.ImageBytes is not { Length: > 0 }) return;

        try
        {
            using var stream = new MemoryStream(item.ImageBytes);
            _previewBitmap?.Dispose();
            _previewBitmap = new Bitmap(stream);
            PreviewImageSource = _previewBitmap;
            PreviewZoom = 1.0;
            IsImagePreviewOpen = true;
        }
        catch
        {
            // Imagen corrupta: no abrir la vista previa.
        }
    }

    public void CloseImagePreview()
    {
        IsImagePreviewOpen = false;
    }

    // Abre la vista previa completa (clic derecho) — solo lectura, exenta para encriptadas.
    private void OpenFullPreview(ClipboardItem item)
    {
        if (item is null) return;
        if (item.IsEncrypted) return; // exentas

        FullPreviewItem = item;

        if (item.IsImage && item.ImageBytes is { Length: > 0 })
        {
            try
            {
                using var stream = new MemoryStream(item.ImageBytes);
                _fullPreviewBitmap?.Dispose();
                _fullPreviewBitmap = new Bitmap(stream);
                FullPreviewImageSource = _fullPreviewBitmap;
            }
            catch
            {
                FullPreviewImageSource = null;
            }

            FullPreviewText = null;
        }
        else if (item.IsText)
        {
            FullPreviewImageSource = null;
            FullPreviewText = item.Content;
        }
        else if (item.IsFile)
        {
            FullPreviewImageSource = null;
            FullPreviewText = item.FilePaths;
        }
        else
        {
            FullPreviewImageSource = null;
            FullPreviewText = item.Content;
        }

        PreviewZoom = 1.0;
        IsFullPreviewOpen = true;
    }

    public void CloseFullPreview()
    {
        IsFullPreviewOpen = false;
        FullPreviewItem = null;
        FullPreviewText = null;
    }

    public void CloseSettings()
    {
        CloseOrphanReview();
        IsSettingsOpen = false;
        IsRecordingHotkey = false;
    }

    public void CloseOrphanReview()
    {
        if (IsOrphanScanRunning || IsOrphanDeleting)
            CancelOrphanScan();
        IsOrphanReviewOpen = false;
    }

    private void RaiseOrphanUiState()
    {
        this.RaisePropertyChanged(nameof(CanScanOrphanedApps));
        this.RaisePropertyChanged(nameof(CanDeleteSelectedOrphans));
        this.RaisePropertyChanged(nameof(CanCleanSafeCache));
        this.RaisePropertyChanged(nameof(HasOrphanGroups));
    }

    private async Task ScanOrphanedAppsAsync()
    {
        if (!CanScanOrphanedApps) return;

        _orphanScanCts?.Cancel();
        _orphanScanCts?.Dispose();
        _orphanScanCts = new CancellationTokenSource();

        IsOrphanScanRunning = true;
        IsOrphanReviewOpen = true;
        OrphanScanStatus = "Inventariando apps instaladas…";
        OrphanGroups.Clear();
        RaiseOrphanUiState();

        try
        {
            var result = await _orphanedAppScanner.ScanAsync(_orphanScanCts.Token);
            OrphanGroups.Clear();
            foreach (var group in result.Groups)
            {
                group.PropertyChanged += OnOrphanGroupPropertyChanged;
                OrphanGroups.Add(group);
            }

            if (!result.InventoryAvailable)
            {
                OrphanScanStatus = result.Message ?? "No se pudo inventariar las apps instaladas.";
            }
            else if (OrphanGroups.Count == 0)
            {
                OrphanScanStatus = result.Message ?? "No se encontraron restos de apps desinstaladas.";
            }
            else
            {
                var total = OrphanGroups.Sum(g => g.Bytes);
                OrphanScanStatus = $"{OrphanGroups.Count} apps desinstaladas · revisa y confirma antes de borrar.";
                OrphanFreedDisplay = SafeCacheCleanerService.FormatBytes(total);
            }
        }
        catch (OperationCanceledException)
        {
            OrphanScanStatus = "Escaneo cancelado.";
        }
        catch (Exception ex)
        {
            OrphanScanStatus = "Error: " + ex.Message;
        }
        finally
        {
            IsOrphanScanRunning = false;
            RaiseOrphanUiState();
        }
    }

    private async Task DeleteSelectedOrphansAsync()
    {
        if (!CanDeleteSelectedOrphans) return;

        _orphanScanCts?.Cancel();
        _orphanScanCts?.Dispose();
        _orphanScanCts = new CancellationTokenSource();

        IsOrphanDeleting = true;
        OrphanScanStatus = "Eliminando restos seleccionados…";

        try
        {
            var result = await _orphanedAppScanner.DeleteSelectedAsync(OrphanGroups, _orphanScanCts.Token);
            OrphanFreedDisplay = SafeCacheCleanerService.FormatBytes(result.BytesFreed);
            var skipped = result.ErrorsSkipped + result.GroupsSkipped;
            var skippedText = skipped > 0 ? $" · {skipped} omitidos" : string.Empty;
            OrphanScanStatus =
                $"Completado · {result.PathsDeleted} rutas · {SafeCacheCleanerService.FormatBytes(result.BytesFreed)} liberados{skippedText}";

            foreach (var group in OrphanGroups.ToList())
                group.PropertyChanged -= OnOrphanGroupPropertyChanged;
            OrphanGroups.Clear();
        }
        catch (OperationCanceledException)
        {
            OrphanScanStatus = "Borrado cancelado.";
        }
        catch (Exception ex)
        {
            OrphanScanStatus = "Error: " + ex.Message;
        }
        finally
        {
            IsOrphanDeleting = false;
            RaiseOrphanUiState();
        }
    }

    private void CancelOrphanScan()
    {
        if (!IsOrphanScanRunning && !IsOrphanDeleting) return;
        try { _orphanScanCts?.Cancel(); } catch { }
        OrphanScanStatus = "Cancelando…";
    }

    private void OnOrphanGroupPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OrphanedAppGroup.IsSelected))
            this.RaisePropertyChanged(nameof(CanDeleteSelectedOrphans));
    }

    private async Task CleanSafeCacheAsync()
    {
        if (IsCacheCleaning) return;

        _cacheCleanCts?.Cancel();
        _cacheCleanCts?.Dispose();
        _cacheCleanCts = new CancellationTokenSource();

        IsCacheCleaning = true;
        CacheCleanProgress = 0;
        CacheCleanFreedDisplay = "0 B";
        CacheCleanStatus = "Analizando cachés…";
        CacheCleanDetail = string.Empty;

        var progress = new Progress<CacheCleanProgress>(p =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                CacheCleanProgress = p.Percent;
                CacheCleanFreedDisplay = SafeCacheCleanerService.FormatBytes(p.BytesFreed);
                CacheCleanStatus = p.Phase switch
                {
                    "Analizando" => $"Analizando… {p.TotalEligible} archivos candidatos",
                    "Eliminando" => $"Eliminando… {p.FilesDeleted}/{p.TotalEligible}",
                    "Completado" => "Completado",
                    _ => p.Phase
                };
                CacheCleanDetail = p.CurrentPath;
            });
        });

        try
        {
            var result = await _safeCacheCleaner.CleanAsync(progress, _cacheCleanCts.Token);
            CacheCleanProgress = 100;
            CacheCleanFreedDisplay = SafeCacheCleanerService.FormatBytes(result.BytesFreed);
            CacheCleanDetail = string.Empty;
            var skipped = result.ErrorsSkipped > 0
                ? $" · {result.ErrorsSkipped} omitidos"
                : string.Empty;
            CacheCleanStatus =
                $"Completado · {result.FilesDeleted} archivos · {SafeCacheCleanerService.FormatBytes(result.BytesFreed)} liberados{skipped}";
        }
        catch (OperationCanceledException)
        {
            CacheCleanStatus = "Cancelado.";
            CacheCleanDetail = string.Empty;
        }
        catch (Exception ex)
        {
            CacheCleanStatus = "Error: " + ex.Message;
            CacheCleanDetail = string.Empty;
        }
        finally
        {
            IsCacheCleaning = false;
        }
    }

    private void CancelCacheClean()
    {
        if (!IsCacheCleaning) return;
        try { _cacheCleanCts?.Cancel(); } catch { }
        CacheCleanStatus = "Cancelando…";
    }

    private void OpenAskAi()
    {
        if (!IsAskAiEnabled) return;
        IsSettingsOpen = false;
        IsAskAiOpen = true;
        if (string.IsNullOrWhiteSpace(AskAiStatus) || AskAiStatus.StartsWith("Copiado", StringComparison.Ordinal) ||
            AskAiStatus.StartsWith("Error", StringComparison.Ordinal))
        {
            AskAiStatus = "Escribe un prompt y pulsa Enviar. El resultado se copia al historial.";
        }
    }

    public void CloseAskAi()
    {
        if (IsAskAiRunning)
            CancelAskAi();
        IsAskAiOpen = false;
    }

    private void CancelAskAi()
    {
        try { _askAiCts?.Cancel(); } catch { /* ignore */ }
        AskAiStatus = "Cancelando…";
    }

    private async Task RunAskAiAsync()
    {
        if (!IsAskAiEnabled)
        {
            AskAiStatus = "Ask AI está desactivado. Actívalo en Ajustes.";
            return;
        }
        if (IsAskAiRunning) return;
        if (string.IsNullOrWhiteSpace(AskAiPrompt))
        {
            AskAiStatus = "Escribe un prompt primero.";
            return;
        }

        _askAiCts?.Dispose();
        _askAiCts = new CancellationTokenSource();
        IsAskAiRunning = true;
        AskAiStatus = AskAiProviderName == "OpenCode"
            ? "Ejecutando OpenCode…"
            : "Ejecutando Cursor…";

        try
        {
            var result = await _agentBridge.RunAsync(new AgentBridgeRequest
            {
                Provider = AskAiProviderName == "OpenCode" ? AgentProvider.OpenCode : AgentProvider.Cursor,
                Prompt = AskAiPrompt,
                WorkingDirectory = string.IsNullOrWhiteSpace(AskAiCwd) ? null : AskAiCwd
            }, _askAiCts.Token).ConfigureAwait(true);

            if (!result.Success)
            {
                AskAiStatus = "Error: " + (result.ErrorMessage ?? "falló el agente");
                return;
            }

            var text = result.OutputText?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(text))
            {
                AskAiStatus = "Error: el agente no devolvió texto.";
                return;
            }

            await _clipboardService.SetTextAsync(text);
            AskAiStatus = "Copiado al portapapeles e historial.";
        }
        catch (OperationCanceledException)
        {
            AskAiStatus = "Cancelado.";
        }
        catch (Exception ex)
        {
            AskAiStatus = "Error: " + ex.Message;
        }
        finally
        {
            IsAskAiRunning = false;
        }
    }

    // Restaura el atajo por defecto (Ctrl+Cmd+V).
    private void RestoreDefaultHotkey()
    {
        _config.HotkeyModifiers = "Control|Meta";
        _config.HotkeyKey = "V";
        _config.Save();

        IsRecordingHotkey = false;
        RaiseHotkeyChanged();
    }

    // Captura la siguiente combinación de teclas como nuevo atajo global.
    // Devuelve true si la tecla fue consumida (estamos grabando).
    public bool TryCaptureHotkey(Key key, KeyModifiers mods)
    {
        if (!IsRecordingHotkey) return false;

        // Esc cancela la grabación.
        if (key == Key.Escape)
        {
            IsRecordingHotkey = false;
            return true;
        }

        // Solo letras y teclas de función F1-F12.
        bool isLetter = key is >= Key.A and <= Key.Z;
        bool isFunction = key is >= Key.F1 and <= Key.F12;
        if (!isLetter && !isFunction) return true;

        var parts = new List<string>();
        if (mods.HasFlag(KeyModifiers.Control)) parts.Add("Control");
        if (mods.HasFlag(KeyModifiers.Meta)) parts.Add("Meta");
        if (mods.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (mods.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");

        // Exigir al menos Ctrl o Cmd para no interferir con la escritura normal.
        if (!parts.Contains("Control") && !parts.Contains("Meta")) return true;

        _config.HotkeyModifiers = string.Join("|", parts);
        _config.HotkeyKey = key.ToString();
        _config.Save();

        IsRecordingHotkey = false;
        RaiseHotkeyChanged();
        return true;
    }

    private void RaiseHotkeyChanged()
    {
        this.RaisePropertyChanged(nameof(HotkeyDisplay));
        this.RaisePropertyChanged(nameof(RecordButtonText));
        HotkeyChanged?.Invoke();
    }

    private static string FormatHotkey(string modifiers, string key)
    {
        var labels = modifiers
            .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(m => m switch
            {
                "Control" => "Ctrl",
                "Meta" => "Cmd",
                _ => m
            });

        return string.Join(" + ", labels) + " + " + key;
    }

    // Ajusta el zoom de la vista previa (delta > 0 acerca, < 0 aleja).
    public void ZoomPreview(double delta)
    {
        if (!IsImagePreviewOpen && !IsFullPreviewOpen) return;
        // Solo aplicar zoom si la preview visible es de imagen
        if (IsImagePreviewOpen || (IsFullPreviewOpen && FullPreviewItem?.IsImage == true))
        {
            PreviewZoom += delta > 0 ? 0.2 : -0.2;
        }
    }

    // Navega el historial con las flechas del teclado (delta: +1 abajo, -1 arriba).
    public void NavigateHistory(int delta)
    {
        var items = History;
        if (items.Count == 0) return;

        int current = _selectedItem is null ? -1 : items.IndexOf(_selectedItem);
        int next = current < 0
            ? (delta > 0 ? 0 : items.Count - 1)
            : Math.Clamp(current + delta, 0, items.Count - 1);

        if (next == current) return;

        _suppressCopyOnSelect = true;
        try
        {
            SelectedItem = items[next];
        }
        finally
        {
            _suppressCopyOnSelect = false;
        }
    }

    // Construye el predicado de filtro a partir del texto de búsqueda y el tipo.
    private static Func<ClipboardItem, bool> BuildFilter(string? searchText, int typeFilter)
    {
        var term = searchText?.Trim() ?? string.Empty;
        var hasTerm = !string.IsNullOrWhiteSpace(term);

        return item =>
        {
            if (typeFilter == 1 && item.Type != ClipboardItemType.Texto) return false;
            if (typeFilter == 2 && item.Type != ClipboardItemType.Imagen) return false;
            if (typeFilter == 3 && item.Type != ClipboardItemType.Archivo) return false;

            if (!hasTerm) return true;

            return item.Type switch
            {
                ClipboardItemType.Texto when item.IsEncrypted =>
                    !string.IsNullOrEmpty(item.EncryptedTag) &&
                    item.EncryptedTag!.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0,

                ClipboardItemType.Texto =>
                    !string.IsNullOrEmpty(item.Content) &&
                    item.Content.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0,

                ClipboardItemType.Archivo =>
                    !string.IsNullOrEmpty(item.FilePaths) &&
                    item.FilePaths.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0,

                ClipboardItemType.Imagen => false,
                _ => false
            };
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _askAiCts?.Cancel(); } catch { }
        _askAiCts?.Dispose();
        _askAiCts = null;

        try { _cacheCleanCts?.Cancel(); } catch { }
        _cacheCleanCts?.Dispose();
        _cacheCleanCts = null;

        try { _orphanScanCts?.Cancel(); } catch { }
        _orphanScanCts?.Dispose();
        _orphanScanCts = null;

        _clipboardSubscription?.Dispose();
        _purgeSubscription?.Dispose();
        _filterSubscription?.Dispose();
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        PreviewImageSource = null;
        _fullPreviewBitmap?.Dispose();
        _fullPreviewBitmap = null;
        FullPreviewImageSource = null;

        foreach (var item in _historyList.Items)
            item.DisposeImage();

        _historyList.Dispose();
    }

    /// <summary>
    /// Inicialización dependiente de la vista: se llama desde App.axaml.cs tras asignar DataContext.
    /// Muestra el modal al primer arranque si no se ha concedido el permiso.
    /// </summary>
    public void OnViewInitialized()
    {
        if (_config.HasWelcomeDialogShown || !IsAccessibilityPermissionMissing)
            return; // permiso ya concedido o bienvenida ya vista

        IsWelcomeOpen = true;
        _config.AccessibilityPermissionRequested = true;
        _config.Save();
    }

    private async Task VerifyPermissionAsync()
    {
        var ok = await AccessibilityPermissionService.CheckAfterDelay(1500);
        if (ok)
            IsWelcomeOpen = false;
    }

    private void SkipWelcome()
    {
        _config.HasWelcomeDialogShown = true;
        _config.Save();
        IsWelcomeOpen = false;
    }

    /// <summary>Recarga el estado de permisos tras volver de Ajustes.</summary>
    public void RefreshPermissionState()
    {
        this.RaisePropertyChanged(nameof(ShowPasteWarning));
        this.RaisePropertyChanged(nameof(IsAccessibilityPermissionMissing));
    }
}