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

            return await _context.Users
        .Include(u => u.Company)
        .FirstOrDefaultAsync(u => u.UserId == userId);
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

        [HttpGet("me")]
        public async Task<IActionResult> GetUserInfo()
        {
            var user = await GetAuthenticatedUserAsync();
            if (user == null)
                return Unauthorized("User not authenticated.");

            string? profilePictureUrl = null;
            var uploadsFolder = Path.Combine("UserProfiles");
            var fileNameBase = $"user_{user.UserId}";
            var imageExtensions = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".tiff" };

            // Find the first file that matches the pattern user_{userId}.* in the uploads folder
            var directoryInfo = new DirectoryInfo(uploadsFolder);
            if (directoryInfo.Exists)
            {
                var userFiles = directoryInfo.GetFiles($"{fileNameBase}.*");
                var userFile = userFiles.FirstOrDefault(f => imageExtensions.Contains(f.Extension.ToLower()));
                if (userFile != null)
                {
                    var request = HttpContext.Request;
                    var baseUrl = $"{request.Scheme}://{request.Host}";
                    profilePictureUrl = $"{baseUrl}/UserProfiles/{userFile.Name}";
                }
            }

            return Ok(new
            {
                name = user.Username,
                email = user.Email,
                company = user.Company?.CompanyName,
                profilePicture = profilePictureUrl
            });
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
                var fileNameBase = $"user_{user.UserId}";
                var imageExtensions = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".tiff" };

                // Delete old profile pictures for this user
                foreach (var ext in imageExtensions)
                {
                    var oldFile = Path.Combine(uploadsFolder, fileNameBase + ext);
                    if (System.IO.File.Exists(oldFile))
                    {
                        System.IO.File.Delete(oldFile);
                    }
                }

                // Save the new profile picture
                var newFileName = fileNameBase + Path.GetExtension(request.ProfilePicture.FileName).ToLower();
                var newFilePath = Path.Combine(uploadsFolder, newFileName);

                using (var stream = new FileStream(newFilePath, FileMode.Create))
                {
                    await request.ProfilePicture.CopyToAsync(stream);
                }
            }

            await _context.SaveChangesAsync();
            return Ok(new { Message = "Profile updated successfully." });
        }


    }
}
