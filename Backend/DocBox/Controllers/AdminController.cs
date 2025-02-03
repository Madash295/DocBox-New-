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
