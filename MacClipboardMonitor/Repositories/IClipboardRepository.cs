using System.Collections.Generic;
using System.Threading.Tasks;
using MacClipboardMonitor.Models;
using MacClipboardMonitor.Services;

namespace MacClipboardMonitor.Repositories;

public interface IClipboardRepository
{
    // Límite por defecto (la config del usuario puede sobrescribirlo).
    public const int DefaultMaxItems = 300;

    AppConfigService Config { get; }

    Task<List<ClipboardItem>> GetRecentItemsAsync(int? limit = null);
    Task<ClipboardItem> AddItemAsync(ClipboardItem item);
    Task DeleteItemAsync(int id);
    Task ClearAllAsync();
    Task PurgeExpiredAsync();
    Task MarkEncryptedAsync(ClipboardItem item);
    Task UpdateEncryptedTagAsync(int id, string? tag);
    Task SetPinnedAsync(int id, bool isPinned);
    Task TouchAsync(int id);
}
