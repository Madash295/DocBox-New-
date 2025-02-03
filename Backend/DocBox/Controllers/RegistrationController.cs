using DocBox.Models;
using Microsoft.AspNetCore.Mvc;
using System.Threading.Tasks;

namespace DocBox.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class RegistrationController : ControllerBase
    {
        private readonly RegistrationService _registrationService;

        public RegistrationController(RegistrationService registrationService)
        {
            _registrationService = registrationService;
        }

        [HttpPost("register")]
        public async Task<IActionResult> RegisterCompany([FromBody] RegisterCompanyRequest request)
        {
            try
            {
                var message = await _registrationService.RegisterCompany(request.CompanyName, request.Username, request.Email, request.Password, request.ConfirmPassword);
                return Ok(new { Message = message });
            }
            catch (Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }

        [HttpPost("verify-otp")]
        public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpRequest request)
        {
            try
            {
               
                var jwtToken = await _registrationService.VerifyOtpAndRegisterUser(request.Email, request.Otp, request.CompanyName, request.Username, request.Password);
                return Ok(new { Token = jwtToken });
            }
            catch (Exception ex)
            {
                return BadRequest(ex.Message);
            }
        }
    }




}
