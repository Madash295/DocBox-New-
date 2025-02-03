using DocBox.Models;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using System.Threading.Tasks;
using System;
using System.IO;

public class RegistrationService
{
    private readonly DocboxContext _context;
    private readonly string _jwtSecret;
    private readonly SmtpClient _smtpClient;

    public RegistrationService(DocboxContext context, string jwtSecret, SmtpClient smtpClient)
    {
        _context = context;
        _jwtSecret = jwtSecret;
        _smtpClient = smtpClient;
    }

    public async Task<string> RegisterCompany(string companyName, string username, string email, string password, string confirmPassword)
    {
        if (password != confirmPassword)
            throw new Exception("Passwords do not match.");

        var passwordHash = HashPassword(password);

        var otp = GenerateOtp();
        var otpExpiry = DateTime.Now.AddMinutes(5); // OTP expires in 5 minutes

        // Send OTP email
        await SendOtpEmail(email, otp);

        // Store OTP in the database with expiry
        var otpRecord = new OtpRecord
        {
            Email = email,
            Otp = otp,
            ExpiryTime = otpExpiry
        };

        _context.OtpRecords.Add(otpRecord);
        await _context.SaveChangesAsync();

        return "OTP sent to email. Please verify to complete registration.";
    }

    public async Task<string> VerifyOtpAndRegisterUser(string email, string otp, string companyName, string username, string password)
    {
        try
        {
            var otpRecord = await _context.OtpRecords.FirstOrDefaultAsync(o => o.Email == email && o.Otp == otp);

            if (otpRecord == null || otpRecord.ExpiryTime < DateTime.Now)
            {
                throw new Exception("Invalid or expired OTP.");
            }

            var passwordHash = HashPassword(password);

            // Create the company and user directory structure
            var company = new Company
            {
                CompanyName = companyName,
                CompanyRepository = CreateCompanyRepositoryFolder(companyName, email) // Pass both company name and username
            };

            _context.Companies.Add(company);
            await _context.SaveChangesAsync();

            // Create and register the user
            var user = new User
            {
                Username = username,
                PasswordHash = passwordHash,
                Email = email,
                Role = "Admin",
                CompanyId = company.CompanyId
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            // Remove OTP record since it has been used
            _context.OtpRecords.Remove(otpRecord);
            await _context.SaveChangesAsync();

            // Generate JWT token for the user
            return GenerateJwtToken(user);
        }
        catch (DbUpdateException ex)
        {
            // Capture and log the inner exception
            var innerException = ex.InnerException?.Message ?? ex.Message;
            Console.WriteLine($"Error saving data: {innerException}");
            throw new Exception($"Failed to complete registration: {innerException}");
        }
    }

    private string CreateCompanyRepositoryFolder(string companyName, string username)
    {
        // Path for the company folder
        string companyPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", companyName);

        // Ensure the company folder exists
        if (!Directory.Exists(companyPath))
        {
            Directory.CreateDirectory(companyPath);
            Console.WriteLine($"Company directory created successfully at: {companyPath}");
        }
        else
        {
            Console.WriteLine($"Company directory already exists at: {companyPath}"); 
        }

        // Path for the user folder inside the company folder
        string userPath = Path.Combine(companyPath, username);

        // Ensure the user folder exists
        if (!Directory.Exists(userPath))
        {
            Directory.CreateDirectory(userPath);
            Console.WriteLine($"User directory created successfully at: {userPath}"); 
        }
        else
        {
            Console.WriteLine($"User directory already exists at: {userPath}"); 
        }

        return userPath; 
    }

    private async Task SendOtpEmail(string email, string otp)
    {
        var mailMessage = new MailMessage("docbox295@gmail.com", email)
        {
            Subject = "Your OTP for DocBox Registration",
            Body = $"Your OTP is: {otp}. It is valid for 5 minutes.",
            IsBodyHtml = true
        };

        try
        {
            await _smtpClient.SendMailAsync(mailMessage);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error sending OTP email: {ex.Message}");
            throw new Exception("Failed to send OTP email.");
        }
    }

    private string GenerateOtp()
    {
        using (var rng = new RNGCryptoServiceProvider())
        {
            var bytes = new byte[4];
            rng.GetBytes(bytes);
            return BitConverter.ToUInt32(bytes, 0).ToString().Substring(0, 6);
        }
    }

    private string HashPassword(string password)
    {
        using (var sha256 = SHA256.Create())
        {
            var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
            var builder = new StringBuilder();
            foreach (var t in bytes)
            {
                builder.Append(t.ToString("x2"));
            }
            return builder.ToString();
        }
    }

    private string GenerateJwtToken(User user)
    {
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new Claim(ClaimTypes.Role, user.Role)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSecret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: "DocBox",
            audience: "DocBox",
            claims: claims,
            expires: DateTime.Now.AddHours(3),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    internal async Task VerifyOtpAndRegisterUser(string email, string otp)
    {
        throw new NotImplementedException();
    }
}
