using System;
using System.Data;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DocBox.Services
{
    public class BackupService : IHostedService, IDisposable
    {
        private readonly IConfiguration _config;
        private readonly ILogger<BackupService> _logger;
        private readonly IHostEnvironment _env;
        private Timer _timer;
        private const int BACKUP_INTERVAL_HOURS = 24;
        private const int RETENTION_DAYS = 7;

        // Paths
        private string _sourcePath;
        private string _backupRoot;
        private string _appSettingsPath;
        private string _appDataPath;

        public BackupService( IConfiguration config, ILogger<BackupService> logger,IHostEnvironment env)
        {
            _config = config;
            _logger = logger;
            _env = env;
            _backupRoot = @"D:\Backups\DocBox";
            _sourcePath = Path.Combine(_env.ContentRootPath, "wwwroot");
            _appSettingsPath = Path.Combine(_env.ContentRootPath, "appsettings.json");
            _appDataPath = Path.Combine(_env.ContentRootPath, "App_Data");
            Directory.CreateDirectory(_backupRoot);
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Backup Service starting...");

            
            _timer = new Timer(DoBackup, null, TimeSpan.Zero,
                TimeSpan.FromHours(BACKUP_INTERVAL_HOURS));

            return Task.CompletedTask;
        }

        private void DoBackup(object state)
        {
            _logger.LogInformation("Backup started at {time}", DateTime.Now);
            PerformBackup().Wait();  // Run synchronously for timer
        }

        public async Task PerformBackup()
        {
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string backupPath = Path.Combine(_backupRoot, $"Backup_{timestamp}");

            try
            {
                // Create backup directory structure
                Directory.CreateDirectory(backupPath);
                string dbBackupPath = Path.Combine(backupPath, "Database");
                string filesBackupPath = Path.Combine(backupPath, "Files");
                string configBackupPath = Path.Combine(backupPath, "Config");
                Directory.CreateDirectory(dbBackupPath);
                Directory.CreateDirectory(filesBackupPath);
                Directory.CreateDirectory(configBackupPath);

                // Perform backups
                BackupDatabase(dbBackupPath);
                DirectoryCopy(_sourcePath, filesBackupPath, true);
                BackupConfiguration(configBackupPath);

                // Apply retention policy
                ApplyRetentionPolicy();

                _logger.LogInformation("Backup completed successfully at {time}", DateTime.Now);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Backup failed: {message}", ex.Message);
            }
        }

        private void BackupDatabase(string backupDir)
        {
            string connectionString = _config.GetConnectionString("docbox_db");
            string databaseName = "docbox"; // From your connection string
            string backupFile = Path.Combine(backupDir, $"{databaseName}_{DateTime.Now:yyyyMMdd}.bak");

            using (SqlConnection conn = new SqlConnection(connectionString))
            {
                conn.Open();
                string backupCommand = $@"
                    BACKUP DATABASE [{databaseName}] 
                    TO DISK = '{backupFile}' 
                    WITH FORMAT, 
                         MEDIANAME = 'DocBoxBackups', 
                         NAME = 'Full Backup of {databaseName}',
                         CHECKSUM;
                ";

                using (SqlCommand cmd = new SqlCommand(backupCommand, conn))
                {
                    cmd.CommandTimeout = 0;
                    cmd.ExecuteNonQuery();
                }
            }

            _logger.LogInformation("Database backup created: {file}", backupFile);
        }

        private void BackupConfiguration(string configBackupPath)
        {
            try
            {
                // Backup appsettings.json
                if (File.Exists(_appSettingsPath))
                {
                    string destFile = Path.Combine(configBackupPath, "appsettings.json");
                    File.Copy(_appSettingsPath, destFile, true);
                }

                // Backup App_Data directory
                if (Directory.Exists(_appDataPath))
                {
                    string destDir = Path.Combine(configBackupPath, "App_Data");
                    DirectoryCopy(_appDataPath, destDir, true);
                }

                _logger.LogInformation("Configuration backup complete");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Configuration backup failed");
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

        private void ApplyRetentionPolicy()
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

        public Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Backup Service stopping...");
            _timer?.Change(Timeout.Infinite, 0);
            return Task.CompletedTask;
        }

        public void Dispose()
        {
            _timer?.Dispose();
        }
    }
}