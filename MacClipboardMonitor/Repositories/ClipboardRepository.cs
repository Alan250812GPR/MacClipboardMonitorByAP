using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MacClipboardMonitor.Data;
using MacClipboardMonitor.Models;
using MacClipboardMonitor.Services;
using Microsoft.EntityFrameworkCore;

namespace MacClipboardMonitor.Repositories;

public class ClipboardRepository : IClipboardRepository
{
    private readonly AppDbContext _dbContext;

    public AppConfigService Config { get; }

    public ClipboardRepository(AppDbContext dbContext, AppConfigService config)
    {
        _dbContext = dbContext;
        Config = config;
    }

    public async Task<List<ClipboardItem>> GetRecentItemsAsync(int? limit = null)
    {
        await PurgeExpiredAsync();

        var take = limit ?? Config.MaxItems;
        return await _dbContext.ClipboardItems
            .OrderByDescending(x => x.IsPinned)
            .ThenByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(take)
            .ToListAsync();
    }

    public async Task<ClipboardItem> AddItemAsync(ClipboardItem item)
    {
        // 1. Anti-duplicados según el tipo: si existe, mover al tope (Touch) para preservar LIFO en DB
        var existing = await FindDuplicateAsync(item);
        if (existing != null)
        {
            existing.CreatedAt = DateTime.Now;
            await _dbContext.SaveChangesAsync();
            return existing;
        }

        // 2. Limpieza por caducidad
        await PurgeExpiredAsync();

        // 3. Guardar el nuevo elemento
        _dbContext.ClipboardItems.Add(item);
        await _dbContext.SaveChangesAsync();

        // 4. Límite de seguridad global (sin tocar encriptadas ni fijadas)
        var maxItems = Config.MaxItems;
        var count = await _dbContext.ClipboardItems.CountAsync();
        if (count > maxItems)
        {
            var excess = count - maxItems;
            var oldItems = await _dbContext.ClipboardItems
                .Where(x => !x.IsEncrypted && !x.IsPinned)
                .OrderBy(x => x.CreatedAt)
                .Take(excess)
                .ToListAsync();

            _dbContext.ClipboardItems.RemoveRange(oldItems);
            await _dbContext.SaveChangesAsync();
        }

        return item;
    }

    private async Task<ClipboardItem?> FindDuplicateAsync(ClipboardItem item)
    {
        switch (item.Type)
        {
            case ClipboardItemType.Texto:
                return await _dbContext.ClipboardItems
                    .FirstOrDefaultAsync(x => x.Type == ClipboardItemType.Texto &&
                                              x.Content.ToLower() == item.Content.ToLower());

            case ClipboardItemType.Imagen:
                if (string.IsNullOrEmpty(item.ImageHash)) return null;
                return await _dbContext.ClipboardItems
                    .FirstOrDefaultAsync(x => x.Type == ClipboardItemType.Imagen &&
                                              x.ImageHash == item.ImageHash);

            case ClipboardItemType.Archivo:
                if (string.IsNullOrEmpty(item.FilePaths)) return null;
                return await _dbContext.ClipboardItems
                    .FirstOrDefaultAsync(x => x.Type == ClipboardItemType.Archivo &&
                                              x.FilePaths == item.FilePaths);

            default:
                return null;
        }
    }

    // Actualiza CreatedAt al momento actual para mover el item al tope (LIFO).
    public async Task TouchAsync(int id)
    {
        var tracked = await _dbContext.ClipboardItems.FindAsync(id);
        if (tracked is null) return;
        tracked.CreatedAt = DateTime.Now;
        await _dbContext.SaveChangesAsync();
    }

    // Marca una entrada de texto como encriptada y la persiste.
    public async Task MarkEncryptedAsync(ClipboardItem item)
    {
        var tracked = await _dbContext.ClipboardItems.FindAsync(item.Id);
        if (tracked is null) return;

        tracked.IsEncrypted = true;
        tracked.CipherText = item.CipherText;
        tracked.EncryptedTag = item.EncryptedTag;
        tracked.Content = string.Empty;
        await _dbContext.SaveChangesAsync();
    }

    public async Task UpdateEncryptedTagAsync(int id, string? tag)
    {
        var tracked = await _dbContext.ClipboardItems.FindAsync(id);
        if (tracked is null) return;
        tracked.EncryptedTag = string.IsNullOrWhiteSpace(tag) ? null : tag.Trim();
        await _dbContext.SaveChangesAsync();
    }

    public async Task SetPinnedAsync(int id, bool isPinned)
    {
        var tracked = await _dbContext.ClipboardItems.FindAsync(id);
        if (tracked is null) return;
        tracked.IsPinned = isPinned;
        await _dbContext.SaveChangesAsync();
    }

    public async Task DeleteItemAsync(int id)
    {
        var item = await _dbContext.ClipboardItems.FindAsync(id);
        if (item != null)
        {
            _dbContext.ClipboardItems.Remove(item);
            await _dbContext.SaveChangesAsync();
        }
    }

    // Conserva las entradas encriptadas y fijadas: solo se borran una a una.
    public async Task ClearAllAsync()
    {
        await _dbContext.ClipboardItems
            .Where(x => !x.IsEncrypted && !x.IsPinned)
            .ExecuteDeleteAsync();
    }

    public async Task PurgeExpiredAsync()
    {
        var now = DateTime.Now;
        var textHours = Config.TextRetentionHours;
        var imageHours = Config.ImageRetentionHours;
        var fileHours = Config.FileRetentionHours;

        // 0 = nunca caduca para ese tipo.
        if (textHours > 0)
        {
            var textCutoff = now.AddHours(-textHours);
            await _dbContext.ClipboardItems
                .Where(x => !x.IsEncrypted && !x.IsPinned &&
                            x.Type == ClipboardItemType.Texto &&
                            x.CreatedAt < textCutoff)
                .ExecuteDeleteAsync();
        }

        if (imageHours > 0)
        {
            var imageCutoff = now.AddHours(-imageHours);
            await _dbContext.ClipboardItems
                .Where(x => !x.IsEncrypted && !x.IsPinned &&
                            x.Type == ClipboardItemType.Imagen &&
                            x.CreatedAt < imageCutoff)
                .ExecuteDeleteAsync();
        }

        if (fileHours > 0)
        {
            var fileCutoff = now.AddHours(-fileHours);
            await _dbContext.ClipboardItems
                .Where(x => !x.IsEncrypted && !x.IsPinned &&
                            x.Type == ClipboardItemType.Archivo &&
                            x.CreatedAt < fileCutoff)
                .ExecuteDeleteAsync();
        }
    }
}
