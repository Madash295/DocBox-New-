using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IO;
using System.Threading.Tasks;
using System.Linq;
using DocBox.Models;
using Microsoft.AspNetCore.Authorization;

namespace DocBox.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "SuperAdmin")]
    public class SuperAdminController : ControllerBase
    {
        private readonly DocboxContext _context;
        private readonly IConfiguration _configuration;
        public SuperAdminController(DocboxContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;

        }

        [HttpGet("company-stats")]
        public async Task<IActionResult> GetCompanyStats()
        {
            var companies = await _context.Companies
                .Include(c => c.Users)
                .ToListAsync();

            var result = new List<object>();

            foreach (var company in companies)
            {
                // Calculate storage used by summing all files in the company's repository
                long storageBytes = 0;
                if (!string.IsNullOrEmpty(company.CompanyRepository))
                {
                    var repoPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", company.CompanyRepository);
                    if (Directory.Exists(repoPath))
                    {
                        var files = Directory.GetFiles(repoPath, "*", SearchOption.AllDirectories);
                        foreach (var file in files)
                        {
                            var info = new FileInfo(file);
                            storageBytes += info.Length;
                        }
                    }
                }

                result.Add(new
                {
                    CompanyId = company.CompanyId,
                    CompanyName = company.CompanyName,
                    UserCount = company.Users.Count,
                    StorageUsedMB = Math.Round(storageBytes / (1024.0 * 1024.0), 2),
                    CreatedAt = company.CreatedAt?.ToString("yyyy-MM-dd HH:mm") ?? "N/A"
                });
            }

            return Ok(result);
        }

        [HttpDelete("remove-company/{companyId}")]
        public async Task<IActionResult> RemoveCompany(int companyId)
        {
            var company = await _context.Companies
                .Include(c => c.Users)
                .FirstOrDefaultAsync(c => c.CompanyId == companyId);

            if (company == null)
                return NotFound("Company not found.");

            var userIds = company.Users.Select(u => u.UserId).ToList();

            if (userIds.Any())
            {
                // Remove FileAccessControls related to FileSharings
                var fileSharingIds = await _context.FileSharings
                    .Where(fs => userIds.Contains(fs.SharedWithUserId) || userIds.Contains(fs.OwnerUserId))
                    .Select(fs => fs.FileSharingId)
                    .ToListAsync();

                var fileAccessControls = _context.FileAccessControls
                    .Where(fac => fileSharingIds.Contains(fac.FileSharingId));
                _context.FileAccessControls.RemoveRange(fileAccessControls);

                // Remove FileSharings
                var fileSharings = _context.FileSharings
                    .Where(fs => userIds.Contains(fs.SharedWithUserId) || userIds.Contains(fs.OwnerUserId));
                _context.FileSharings.RemoveRange(fileSharings);

                // Remove FileShareLogs
                var fileShareLogs = _context.FileShareLogs
                    .Where(fsl => userIds.Contains(fsl.SharedWithUserId) || userIds.Contains(fsl.OwnerUserId));
                _context.FileShareLogs.RemoveRange(fileShareLogs);

                // Remove FileAccessLogs
                var fileAccessLogs = _context.FileAccessLogs
                    .Where(fal => userIds.Contains(fal.UserId));
                _context.FileAccessLogs.RemoveRange(fileAccessLogs);

                // Remove FileVersions
                var fileVersions = _context.FileVersions
                    .Where(fv => userIds.Contains(fv.UserId));
                _context.FileVersions.RemoveRange(fileVersions);

                // Remove UserActivities
                var userActivities = _context.UserActivities
                    .Where(ua => userIds.Contains(ua.UserId));
                _context.UserActivities.RemoveRange(userActivities);

                // Remove Users
                _context.Users.RemoveRange(company.Users);
            }

            // Remove company
            _context.Companies.Remove(company);
            await _context.SaveChangesAsync();

            // Remove repository folder
            if (!string.IsNullOrEmpty(company.CompanyRepository))
            {
                var repoPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", company.CompanyRepository);
                if (Directory.Exists(repoPath))
                {
                    Directory.Delete(repoPath, true);
                }
            }

            return Ok(new { message = "Company and repository removed successfully." });
        }


        [HttpGet("backup-info")]
        public IActionResult GetBackupInfo()
        {
            var backupRoot = @"D:\Backups\DocBox"; 
            if (!Directory.Exists(backupRoot))
                return Ok(new List<object>());

            var backupDirs = new DirectoryInfo(backupRoot).GetDirectories();
            var result = backupDirs
                .OrderByDescending(d => d.CreationTime)
                .Select(dir => new
                {
                    Name = dir.Name,
                    CreatedAt = dir.CreationTime,
                    SizeMB = Math.Round(GetDirectorySize(dir) / (1024.0 * 1024.0), 2),
                    HasDatabase = Directory.Exists(Path.Combine(dir.FullName, "Database")),
                    HasFiles = Directory.Exists(Path.Combine(dir.FullName, "Files")),
                    HasConfig = Directory.Exists(Path.Combine(dir.FullName, "Config"))
                })
                .ToList();

            return Ok(result);
        }

        private long GetDirectorySize(DirectoryInfo dir)
        {
            long size = 0;
            foreach (var file in dir.GetFiles("*", SearchOption.AllDirectories))
            {
                size += file.Length;
            }
            return size;
        }

        [HttpGet("users-joined")]
        public async Task<IActionResult> GetUsersJoined([FromQuery] DateTime from, [FromQuery] DateTime to)
        {
            var users = await _context.Users
                .Include(u => u.Company)
                .Where(u => u.CreatedAt >= from && u.CreatedAt <= to)
                .Select(u => new
                {
                    UserId = u.UserId,
                    UserName = u.Username,
                    Email = u.Email,
                    CompanyId = u.CompanyId,
                    CompanyName = u.Company.CompanyName,
                    JoinedAt = u.CreatedAt
                })
                .ToListAsync();

            return Ok(users);
        }

        [HttpPost("restore-backup")]
        public async Task<IActionResult> RestoreBackup([FromBody] string backupFolderName)
        {
            var backupRoot = _configuration.GetSection("Backup")["OutputFolder"] ?? @"D:\Backups\DocBox";
            var backupPath = Path.Combine(backupRoot, backupFolderName);

            if (!Directory.Exists(backupPath))
                return NotFound("Backup folder not found.");

            // 1. Restore database
            var dbBackupDir = Path.Combine(backupPath, "Database");
            var dbBackupFile = Directory.Exists(dbBackupDir)
                ? Directory.GetFiles(dbBackupDir, "*.bak").FirstOrDefault()
                : null;

            if (dbBackupFile != null)
            {
                var connectionString = _configuration.GetConnectionString("docbox_db");
                var sql = $@"
            USE master;
            ALTER DATABASE [docbox] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
            RESTORE DATABASE [docbox] FROM DISK = N'{dbBackupFile}' WITH REPLACE;
            ALTER DATABASE [docbox] SET MULTI_USER;
        ";

                using (var connection = new System.Data.SqlClient.SqlConnection(connectionString))
                {
                    await connection.OpenAsync();
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = sql;
                        await command.ExecuteNonQueryAsync();
                    }
                }
            }

            // ... (rest of the restore logic remains the same)
            return Ok(new { message = "Backup restored. Please restart the application." });
        }

    }
}
