using System.IO;
using MacClipboardMonitor.Models;
using MacClipboardMonitor.Services;
using Microsoft.EntityFrameworkCore;

namespace MacClipboardMonitor.Data;

public class AppDbContext : DbContext
{
    public DbSet<ClipboardItem> ClipboardItems { get; set; }

    public AppDbContext()
    {
        AppPaths.EnsureInitialized();
        Database.EnsureCreated();
        EnsureSchemaColumns();
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        AppPaths.EnsureInitialized();
        optionsBuilder.UseSqlite($"Data Source={AppPaths.DbPath}");
    }

    // Como no usamos migraciones, agregamos las columnas nuevas si la DB ya existía.
    private void EnsureSchemaColumns()
    {
        try { Database.ExecuteSqlRaw("ALTER TABLE ClipboardItems ADD COLUMN Type INTEGER NOT NULL DEFAULT 0"); } catch { /* ya existe */ }
        try { Database.ExecuteSqlRaw("ALTER TABLE ClipboardItems ADD COLUMN FilePaths TEXT NULL"); } catch { /* ya existe */ }
        try { Database.ExecuteSqlRaw("ALTER TABLE ClipboardItems ADD COLUMN ImageHash TEXT NULL"); } catch { /* ya existe */ }
        try { Database.ExecuteSqlRaw("ALTER TABLE ClipboardItems ADD COLUMN IsEncrypted INTEGER NOT NULL DEFAULT 0"); } catch { /* ya existe */ }
        try { Database.ExecuteSqlRaw("ALTER TABLE ClipboardItems ADD COLUMN CipherText TEXT NULL"); } catch { /* ya existe */ }
        try { Database.ExecuteSqlRaw("ALTER TABLE ClipboardItems ADD COLUMN EncryptedTag TEXT NULL"); } catch { /* ya existe */ }
        try { Database.ExecuteSqlRaw("ALTER TABLE ClipboardItems ADD COLUMN IsPinned INTEGER NOT NULL DEFAULT 0"); } catch { /* ya existe */ }

        try { Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_ClipboardItems_CreatedAt ON ClipboardItems (CreatedAt)"); } catch { /* ignorar */ }
        try { Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_ClipboardItems_ImageHash ON ClipboardItems (ImageHash)"); } catch { /* ignorar */ }
        try { Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_ClipboardItems_Type_CreatedAt ON ClipboardItems (Type, CreatedAt)"); } catch { /* ignorar */ }
        try { Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_ClipboardItems_IsPinned ON ClipboardItems (IsPinned)"); } catch { /* ignorar */ }
    }
}
