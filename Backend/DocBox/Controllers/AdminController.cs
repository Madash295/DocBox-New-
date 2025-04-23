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
        if (user.Company == null || string.IsNullOrEmpty(user.Email))
        {
            throw new ArgumentException("User's company or email is missing.");
        }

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
}
