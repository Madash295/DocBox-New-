namespace DocBox.Models
{
    public class UpdateProfileRequest
    {

         public string Username { get; set; }
    public string? Password { get; set; }
    public IFormFile? ProfilePicture { get; set; }
    }
}
