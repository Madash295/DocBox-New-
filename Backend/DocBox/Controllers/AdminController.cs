using DocBox.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Net.Mail;


[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class AdminController : ControllerBase
{
    private readonly DocboxContext _context;
    private readonly SmtpClient _smtpClient;
    public AdminController(DocboxContext context, SmtpClient smtpClient)
    {
        _context = context;
        _smtpClient = smtpClient;
    }

    [HttpPost("add-user")]
    public async Task<IActionResult> AddUser([FromBody] AddUserRequest request)
    {

        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return BadRequest("Invalid request data.");
        }

      
        var adminUser = await _context.Users
            .Include(u => u.Company)
            .FirstOrDefaultAsync(u => u.UserId == int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)));

        if (adminUser == null || adminUser.Role != "Admin")
        {
            return Unauthorized("You are not authorized to add users.");
        }

        
        if (await _context.Users.AnyAsync(u => u.Email == request.Email))
        {
            return Conflict("A user with this email already exists.");
        }

        
        var randomUsername = GenerateRandomString(8); 
        var randomPassword = GenerateRandomString(12); 

    
        var passwordHash = HashPassword(randomPassword);

       
        var newUser = new User
        {
            Username = randomUsername,
            Email = request.Email,
            PasswordHash = passwordHash,
            Role = "User",
            CompanyId = adminUser.CompanyId,
            CreatedAt = DateTime.UtcNow
        };

        _context.Users.Add(newUser);
        await _context.SaveChangesAsync();

        CreateUserFolder(adminUser.Company.CompanyName, newUser.Email);

     
        await SendUserCredentialsEmail(request.Email, randomUsername, randomPassword);

        return Ok(new { Message = "User added successfully. Credentials have been sent to their email." });
    }

    [HttpDelete("remove-user")]
    public async Task<IActionResult> RemoveUser([FromQuery] int userId)
    {
        try
        {
            // Get the admin user making the request
            var adminUser = await _context.Users
                .Include(u => u.Company)
                .FirstOrDefaultAsync(u => u.UserId == int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0"));

            if (adminUser == null || adminUser.Role != "Admin")
            {
                return Unauthorized("You are not authorized to remove users.");
            }

            // Ensure the admin is not trying to remove themselves
            if (adminUser.UserId == userId)
            {
                return BadRequest("You cannot remove yourself.");
            }

            // Fetch the user to be removed
            var userToRemove = await _context.Users
                .Include(u => u.Company)
                .FirstOrDefaultAsync(u => u.UserId == userId);

            if (userToRemove == null)
            {
                return NotFound("User not found.");
            }

            // Ensure the user to be removed is not an admin
            if (userToRemove.Role == "Admin")
            {
                return BadRequest("You cannot remove a user with the Admin role.");
            }

            // Delete the user's folder
            var userFolderPath = GetUserFolderPath(userToRemove);
            if (Directory.Exists(userFolderPath))
            {
                Directory.Delete(userFolderPath, true);
            }

            // Remove related data from FileVersions
            var fileVersions = _context.FileVersions.Where(fv => fv.UserId == userId);
            _context.FileVersions.RemoveRange(fileVersions);

            // Remove related data from FileSharings
            var fileSharingsOwned = _context.FileSharings.Where(fs => fs.OwnerUserId == userId);
            var fileSharingsReceived = _context.FileSharings.Where(fs => fs.SharedWithUserId == userId);
            _context.FileSharings.RemoveRange(fileSharingsOwned);
            _context.FileSharings.RemoveRange(fileSharingsReceived);

            // Remove related data from FileAccessControls
            var fileAccessControls = _context.FileAccessControls
                .Where(fac => fileSharingsOwned.Select(fs => fs.FileSharingId).Contains(fac.FileSharingId));
            _context.FileAccessControls.RemoveRange(fileAccessControls);

            // Remove the user from the database
            _context.Users.Remove(userToRemove);

            // Save changes to the database
            await _context.SaveChangesAsync();

            return Ok(new { Message = "User and associated data removed successfully." });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error removing user: {ex.Message}");
            return StatusCode(500, "An error occurred while removing the user.");
        }
    }



    private void CreateUserFolder(string companyName, string email)
    {
       
        string companyPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", companyName);

        
        if (!Directory.Exists(companyPath))
        {
            Directory.CreateDirectory(companyPath);
        }

        string userPath = Path.Combine(companyPath, email);

       
        if (!Directory.Exists(userPath))
        {
            Directory.CreateDirectory(userPath);
        }
    }

    private string GenerateRandomString(int length)
    {
        const string chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        var random = new Random();
        return new string(Enumerable.Repeat(chars, length)
            .Select(s => s[random.Next(s.Length)]).ToArray());
    }

    private string HashPassword(string password)
    {
        using var sha256 = SHA256.Create();
        var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
        return BitConverter.ToString(bytes).Replace("-", "").ToLower();
    }





    private string GetUserFolderPath(User user)
    {
        if (user.Company == null || string.IsNullOrWhiteSpace(user.Email))
            throw new ArgumentException("User's company or email is missing.");

        return Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", user.Company.CompanyName, user.Email);
    }





    private async Task SendUserCredentialsEmail(string email, string username, string password)
    {
        var mailMessage = new MailMessage("docbox295@gmail.com", email)
        {
            Subject = "Your DocBox Account Credentials",
            Body = $"Hello,\n\nYour DocBox account has been created.\n\nUsername: {username}\nPassword: {password}\n\nPlease log in and update your details.\n\nThank you!",
            IsBodyHtml = false
        };

        try
        {
            await _smtpClient.SendMailAsync(mailMessage);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error sending user credentials email: {ex.Message}");
            throw new Exception("Failed to send user credentials email.");
        }
    }

    
  
    [HttpGet("dashboard-stats")]
    public async Task<IActionResult> GetDashboardStats()
    {
        try
        {
            var adminUser = await _context.Users
                .FirstOrDefaultAsync(u => u.UserId == int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)));

            if (adminUser == null || adminUser.Role != "Admin")
            {
                return Unauthorized("You are not authorized.");
            }

            var companyId = adminUser.CompanyId;
            var company = await _context.Companies.FindAsync(companyId);
            var stats = new DashboardStats();

            // 1. Active/Inactive users (last 30 days)
            var activeThreshold = DateTime.UtcNow.AddDays(-30);
            var users = await _context.Users
                .Where(u => u.CompanyId == companyId)
                .ToListAsync();

            stats.ActiveUsers = users.Count(u =>
                u.UserActivities.Any(a => a.LoginTime > activeThreshold));

            stats.InactiveUsers = users.Count - stats.ActiveUsers;

            // 2. Last login times
            stats.UserLoginTimes = await _context.Users
                .Where(u => u.CompanyId == companyId)
                .Select(u => new UserLoginInfo
                {
                    UserId = u.UserId,
                    Email = u.Email,
                    LastLogin = u.UserActivities.Max(a => (DateTime?)a.LoginTime)
                })
                .OrderByDescending(u => u.LastLogin)
                .ToListAsync();

            // 3. File upload stats (from directories)
            var companyPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", company.CompanyName);
            stats.FileUploadStats = new List<FileUploadStat>();

            foreach (var user in users)
            {
                var userPath = Path.Combine(companyPath, user.Email);
                var fileCount = 0;
                var totalSize = 0L;

                if (Directory.Exists(userPath))
                {
                    var files = Directory.GetFiles(userPath, "*", SearchOption.AllDirectories)
                        .Where(f =>
                        {
                            var relativePath = Path.GetRelativePath(userPath, f);
                           
                            return !relativePath.StartsWith("versions" + Path.DirectorySeparatorChar) &&
                                   !relativePath.StartsWith("trashed" + Path.DirectorySeparatorChar);
                        })
                        .ToList();

                    fileCount = files.Count;
                    totalSize = files.Sum(f => new FileInfo(f).Length);
                }

                stats.FileUploadStats.Add(new FileUploadStat
                {
                    UserId = user.UserId,
                    Email = user.Email,
                    FileCount = fileCount,
                    TotalSize = totalSize
                });
            }

            // 4. Most active files (using new FileAccessLogs table)
            stats.MostActiveFiles = await _context.FileVersions
                .Where(f => f.User.CompanyId == companyId)
                .Select(f => new FileActivity
                {
                    FileName = Path.GetFileName(f.FilePath),
                    DownloadCount = _context.FileAccessLogs
                        .Count(a => a.FileVersionId == f.Id && a.AccessType == "Download"),
                    ShareCount = _context.FileShareLogs
                        .Count(s => s.FileVersionId == f.Id)
                })
                .OrderByDescending(f => f.DownloadCount + f.ShareCount)
                .Take(10)
                .ToListAsync();

            stats.TopSenders = await _context.FileShareLogs
           .Include(fs => fs.OwnerUser) // Add this line
           .Where(fs => fs.OwnerUser.CompanyId == companyId)
           .GroupBy(fs => fs.OwnerUserId)
           .Select(g => new UserActivityStat
           {
               UserId = g.Key,
               Email = g.First().OwnerUser.Email, // Now accessible
               ActivityCount = g.Count()
           })
           .OrderByDescending(u => u.ActivityCount)
           .Take(5)
           .ToListAsync();

            // 6. Top receivers (using new FileShareLogs table) - FIXED
            stats.TopReceivers = await _context.FileShareLogs
                .Include(fs => fs.SharedWithUser) // Add this line
                .Where(fs => fs.SharedWithUser.CompanyId == companyId)
                .GroupBy(fs => fs.SharedWithUserId)
                .Select(g => new UserActivityStat
                {
                    UserId = g.Key,
                    Email = g.First().SharedWithUser.Email, // Now accessible
                    ActivityCount = g.Count()
                })
                .OrderByDescending(u => u.ActivityCount)
                .Take(5)
                .ToListAsync();

            return Ok(stats);
           
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error fetching dashboard stats: {ex.Message}");
            return StatusCode(500, "An error occurred while fetching dashboard statistics.");
        }
    }

    // Helper methods for formatting
    private static string FormatRelativeTime(DateTime date)
    {
        var span = DateTime.UtcNow - date;
        if (span.Days > 30) return $"{(int)(span.Days / 30)} months ago";
        if (span.Days > 0) return $"{span.Days} days ago";
        if (span.Hours > 0) return $"{span.Hours} hours ago";
        if (span.Minutes > 0) return $"{span.Minutes} minutes ago";
        return "Just now";
    }

    private static string FormatSize(long bytes)
    {
        string[] sizes = { "B", "KB", "MB", "GB" };
        var order = 0;
        double len = bytes;
        while (len >= 1024 && order < sizes.Length - 1)
        {
            order++;
            len /= 1024;
        }
        return $"{len:0.##} {sizes[order]}";
    }

    [HttpGet("user-file-type-counts")]
    public async Task<IActionResult> GetUserFileTypeCounts([FromQuery] int userId)
    {
        var user = await _context.Users
            .Include(u => u.Company)
            .FirstOrDefaultAsync(u => u.UserId == userId);

        if (user == null)
            return NotFound("User not found.");

        if (user.Company == null || string.IsNullOrWhiteSpace(user.Email))
            return BadRequest("User's company or email is missing.");

        var userFolder = GetUserFolderPath(user);
        if (!Directory.Exists(userFolder))
            return Ok(new { Documents = 0, Excel = 0, PowerPoint = 0 });

        var docExtensions = new[] { ".doc", ".docx", ".pdf", ".txt" };
        var excelExtensions = new[] { ".xls", ".xlsx" };
        var pptExtensions = new[] { ".ppt", ".pptx" };

        var files = Directory.GetFiles(userFolder, "*", SearchOption.AllDirectories)
            .Where(f =>
            {
                var rel = Path.GetRelativePath(userFolder, f);
                return !rel.StartsWith("versions" + Path.DirectorySeparatorChar) &&
                       !rel.StartsWith("trashed" + Path.DirectorySeparatorChar);
            })
            .ToList();

        int totalFiles = files.Count;
        if (totalFiles == 0)
            return Ok(new { Documents = 0, Excel = 0, PowerPoint = 0 });

        int docCount = files.Count(f => docExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));
        int excelCount = files.Count(f => excelExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));
        int pptCount = files.Count(f => pptExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase));

        double docPercent = (double)docCount / totalFiles * 100;
        double excelPercent = (double)excelCount / totalFiles * 100;
        double pptPercent = (double)pptCount / totalFiles * 100;

        return Ok(new
        {
            Documents = Math.Round(docPercent, 2),
            Excel = Math.Round(excelPercent, 2),
            PowerPoint = Math.Round(pptPercent, 2)
        });
    }


    

    #region models
    public class DashboardStats
    {
        public int ActiveUsers { get; set; }
        public int InactiveUsers { get; set; }
        public List<UserLoginInfo> UserLoginTimes { get; set; }
        public List<FileUploadStat> FileUploadStats { get; set; }
        public List<FileActivity> MostActiveFiles { get; set; }
        public List<UserActivityStat> TopSenders { get; set; }
        public List<UserActivityStat> TopReceivers { get; set; }
    }

    public class UserLoginInfo
    {
        public int UserId { get; set; }
        public string Email { get; set; }
        public DateTime? LastLogin { get; set; }
        public string LastLoginRelative => LastLogin.HasValue
            ? FormatRelativeTime(LastLogin.Value)
            : "Never";
    }

    public class FileUploadStat
    {
        public int UserId { get; set; }
        public string Email { get; set; }
        public int FileCount { get; set; }
        public long TotalSize { get; set; }
        public string FormattedSize => FormatSize(TotalSize);
    }

    public class FileActivity
    {
        public string FileName { get; set; }
        public int DownloadCount { get; set; }
        public int ShareCount { get; set; }
    }

    public class UserActivityStat
    {
        public int UserId { get; set; }
        public string Email { get; set; }
        public int ActivityCount { get; set; }
    }
    #endregion

}
