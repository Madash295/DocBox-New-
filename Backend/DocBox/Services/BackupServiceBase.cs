// C#
public abstract class BackupServiceBase : IHostedService, IDisposable
{
    protected readonly ILogger _logger;
    protected Timer _timer;

    protected BackupServiceBase(ILogger logger)
    {
        _logger = logger;
    }

    public virtual Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Backup Service starting...");
        _timer = new Timer(DoBackup, null, TimeSpan.Zero, TimeSpan.FromHours(24));
        return Task.CompletedTask;
    }

    public virtual Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Backup Service stopping...");
        _timer?.Change(Timeout.Infinite, 0);
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _timer?.Dispose();
    }

    private void DoBackup(object state)
    {
        _logger.LogInformation("Backup started at {time}", DateTime.Now);
        PerformBackup().Wait();
    }

    // Template Method
    public async Task PerformBackup()
    {
        try
        {
            string backupPath = PrepareBackupDirectory();
            await BackupDatabaseAsync(backupPath);
            await BackupFilesAsync(backupPath);
            await BackupConfigurationAsync(backupPath);
            ApplyRetentionPolicy();
            _logger.LogInformation("Backup completed successfully at {time}", DateTime.Now);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Backup failed: {message}", ex.Message);
        }
    }

    // Steps (can be overridden)
    protected abstract string PrepareBackupDirectory();
    protected virtual Task BackupDatabaseAsync(string backupPath) => Task.CompletedTask;
    protected virtual Task BackupFilesAsync(string backupPath) => Task.CompletedTask;
    protected virtual Task BackupConfigurationAsync(string backupPath) => Task.CompletedTask;
    protected virtual void ApplyRetentionPolicy() { }
}
