using DocBox.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace DocBox.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class UserController : ControllerBase
    {

        private readonly DocboxContext _context;
        public UserController(DocboxContext context)
        {
            _context = context;
        }

        // Helper method to get the authenticated user
        private async Task<User?> GetAuthenticatedUserAsync()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier);
            if (userIdClaim == null)
                return null;

            if (!int.TryParse(userIdClaim.Value, out int userId))
                return null;

            return await _context.Users.FirstOrDefaultAsync(u => u.UserId == userId);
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


        [HttpPost("update-profile")]
        public async Task<IActionResult> UpdateProfile([FromForm] UpdateProfileRequest request)
        {
            var user = await GetAuthenticatedUserAsync();
            if (user == null)
                return Unauthorized("User not authenticated.");

            user.Username = request.Username;

            if (!string.IsNullOrWhiteSpace(request.Password))
            {
                user.PasswordHash = HashPassword(request.Password);
            }

            if (request.ProfilePicture != null)
            {
                var uploadsFolder = Path.Combine("UserProfiles");
                Directory.CreateDirectory(uploadsFolder);
                var fileName = $"user_{user.UserId}{Path.GetExtension(request.ProfilePicture.FileName)}";
                var filePath = Path.Combine(uploadsFolder, fileName);

                using (var stream = new FileStream(filePath, FileMode.Create))
                {
                    await request.ProfilePicture.CopyToAsync(stream);
                }
                // No need to update the user model
            }

            await _context.SaveChangesAsync();
            return Ok(new { Message = "Profile updated successfully." });
        }


    }
}
