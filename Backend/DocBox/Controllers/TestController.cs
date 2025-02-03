using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace DocBox.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class TestController : ControllerBase
    {
        private readonly EmailService _emailService;

        public TestController(EmailService emailService)
        {
            _emailService = emailService;
        }

        [HttpGet("sendemail")]
        public async Task<IActionResult> SendTestEmail()
        {
            await _emailService.SendEmailAsync("alihashir295@gmail.com","Test Email", "<p>This is a test email.</p>");
            return Ok("Email sent successfully.");
        }
    }
}
