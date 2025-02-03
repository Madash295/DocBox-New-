using DocBox.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Security.Cryptography;

[ApiController]
[Route("api/[controller]")]
public class LoginController : ControllerBase
{
    private readonly DocboxContext _context;
    private readonly string _jwtSecret;

    public LoginController(DocboxContext context, IConfiguration configuration)
    {
        _context = context;
        _jwtSecret = configuration["JwtSettings:Secret"];
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest loginRequest)
    {
        var user = await _context.Users.FirstOrDefaultAsync(u => u.Email == loginRequest.Email);

        if (user == null || !VerifyPassword(loginRequest.Password, user.PasswordHash))
        {
            return Unauthorized("Invalid email or password.");
        }

        var token = GenerateJwtToken(user);

        return Ok(new
        {
            Token = token,
            Role = user.Role,
            UserFolder = GetUserFolder(user)
        });
    }

    private bool VerifyPassword(string enteredPassword, string storedHash)
    {
        using (var sha256 = SHA256.Create())
        {
            var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(enteredPassword));
            var enteredHash = BitConverter.ToString(bytes).Replace("-", "").ToLower();

            return enteredHash == storedHash;
        }
    }

    private string GenerateJwtToken(User user)
    {
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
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

    private string GetUserFolder(User user)
    {
        var company = _context.Companies.FirstOrDefault(c => c.CompanyId == user.CompanyId);
        if (company != null)
        {
            return Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", company.CompanyName, user.Email);
        }
        return null;
    }
}
