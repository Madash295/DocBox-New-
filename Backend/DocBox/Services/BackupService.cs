// C#
using Microsoft.Data.SqlClient;

public class BackupService : BackupServiceBase
{
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;
    private const int RETENTION_DAYS = 7;
    private string _backupRoot;
    private string _sourcePath;
    private string _appSettingsPath;
    private string _appDataPath;

    public BackupService(IConfiguration config, ILogger<BackupService> logger, IHostEnvironment env)
        : base(logger)
    {
        _config = config;
        _env = env;
        _backupRoot = _config.GetSection("Backup")["OutputFolder"] ?? @"D:\Backups\DocBox";
        _sourcePath = Path.Combine(_env.ContentRootPath, "wwwroot");
        _appSettingsPath = Path.Combine(_env.ContentRootPath, "appsettings.json");
        _appDataPath = Path.Combine(_env.ContentRootPath, "App_Data");
        Directory.CreateDirectory(_backupRoot);
    }

    protected override string PrepareBackupDirectory()
    {
        string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string backupPath = Path.Combine(_backupRoot, $"Backup_{timestamp}");
        Directory.CreateDirectory(backupPath);
        Directory.CreateDirectory(Path.Combine(backupPath, "Database"));
        Directory.CreateDirectory(Path.Combine(backupPath, "Files"));
        Directory.CreateDirectory(Path.Combine(backupPath, "Config"));
        return backupPath;
    }

    protected override async Task BackupDatabaseAsync(string backupPath)
    {
        string dbBackupPath = Path.Combine(backupPath, "Database");
        string connectionString = _config.GetConnectionString("docbox_db");
        string databaseName = "docbox";
        string backupFile = Path.Combine(dbBackupPath, $"{databaseName}_{DateTime.Now:yyyyMMdd}.bak");

        using (var conn = new SqlConnection(connectionString))
        {
            await conn.OpenAsync();
            string backupCommand = $@"
                BACKUP DATABASE [{databaseName}] 
                TO DISK = '{backupFile}' 
                WITH FORMAT, 
                     MEDIANAME = 'DocBoxBackups', 
                     NAME = 'Full Backup of {databaseName}',
                     CHECKSUM;
            ";

            using (var cmd = new SqlCommand(backupCommand, conn))
            {
                cmd.CommandTimeout = 0;
                await cmd.ExecuteNonQueryAsync();
            }
        }

        _logger.LogInformation("Database backup created: {file}", backupFile);
    }

    protected override async Task BackupFilesAsync(string backupPath)
    {
        string filesBackupPath = Path.Combine(backupPath, "Files");
        await Task.Run(() => DirectoryCopy(_sourcePath, filesBackupPath, true));
    }

    protected override async Task BackupConfigurationAsync(string backupPath)
    {
        string configBackupPath = Path.Combine(backupPath, "Config");
        try
        {
            if (File.Exists(_appSettingsPath))
            {
                string destFile = Path.Combine(configBackupPath, "appsettings.json");
                File.Copy(_appSettingsPath, destFile, true);
            }

            if (Directory.Exists(_appDataPath))
            {
                string destDir = Path.Combine(configBackupPath, "App_Data");
                await Task.Run(() => DirectoryCopy(_appDataPath, destDir, true));
            }

            _logger.LogInformation("Configuration backup complete");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Configuration backup failed");
        }
    }

    protected override void ApplyRetentionPolicy()
    {
        try
        {
            var backupDirs = new DirectoryInfo(_backupRoot).GetDirectories();
            var cutoffDate = DateTime.Now.AddDays(-RETENTION_DAYS);
            int deletedCount = 0;

            foreach (var dir in backupDirs)
            {
                if (dir.CreationTime < cutoffDate)
                {
                    dir.Delete(true);
                    deletedCount++;
                    _logger.LogInformation("Deleted old backup: {name}", dir.Name);
                }
            }

            _logger.LogInformation("Retention policy applied. Deleted {count} old backups", deletedCount);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Retention policy error: {message}", ex.Message);
        }
    }

    private void DirectoryCopy(string sourceDir, string destDir, bool copySubDirs)
    {
        var dir = new DirectoryInfo(sourceDir);
        if (!dir.Exists)
        {
            _logger.LogWarning("Source directory does not exist: {path}", sourceDir);
            return;
        }

        Directory.CreateDirectory(destDir);
        var files = dir.GetFiles();

        foreach (var file in files)
        {
            string tempPath = Path.Combine(destDir, file.Name);
            file.CopyTo(tempPath, false);
        }

        if (copySubDirs)
        {
            foreach (var subdir in dir.GetDirectories())
            {
                string tempPath = Path.Combine(destDir, subdir.Name);
                DirectoryCopy(subdir.FullName, tempPath, copySubDirs);
            }
        }
    }
}
