using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using MacClipboardMonitor.Services;

namespace MacClipboardMonitor.Models;

// Grupo de restos de una app que ya no está instalada (solo UI).
public sealed class OrphanedAppGroup : INotifyPropertyChanged
{
    public string Key { get; }
    public string DisplayName { get; }
    public string? BundleId { get; }
    public IReadOnlyList<string> Paths { get; }
    public long Bytes { get; }

    public string SizeDisplay => SafeCacheCleanerService.FormatBytes(Bytes);
    public string PathSummary => string.Join(" · ", Paths.Select(Shorten));
    public string IdentityDisplay => string.IsNullOrWhiteSpace(BundleId) ? DisplayName : BundleId!;

    private bool _isSelected = true;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public OrphanedAppGroup(string key, string displayName, string? bundleId, IReadOnlyList<string> paths, long bytes)
    {
        Key = key;
        DisplayName = displayName;
        BundleId = bundleId;
        Paths = paths;
        Bytes = bytes;
    }

    private static string Shorten(string path)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home) && path.StartsWith(home, StringComparison.Ordinal))
            return "~" + path[home.Length..];
        return path;
    }
}

public sealed class OrphanScanResult
{
    public bool InventoryAvailable { get; init; }
    public IReadOnlyList<OrphanedAppGroup> Groups { get; init; } = Array.Empty<OrphanedAppGroup>();
    public string? Message { get; init; }
}

public sealed class OrphanDeleteResult
{
    public int PathsDeleted { get; init; }
    public long BytesFreed { get; init; }
    public int ErrorsSkipped { get; init; }
    public int GroupsSkipped { get; init; }
}
