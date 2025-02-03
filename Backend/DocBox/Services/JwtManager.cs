using Microsoft.IdentityModel.Tokens;
using Newtonsoft.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Text;

public static class JwtManager
{
    private static string Secret;
    public static void Initialize(IConfiguration configuration)
    {
        Secret = configuration["JwtSettings:OnlyOfficeSecret"];
        if (string.IsNullOrEmpty(Secret))
        {
            throw new Exception("OnlyOfficeSecret is not configured in JwtSettings.");
        }
    }

    public static string Encode(IDictionary<string, object> payload)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(Secret);

        var securityTokenDescriptor = new SecurityTokenDescriptor
        {
            Claims = payload,
            Expires = DateTime.UtcNow.AddMinutes(15),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256)
        };

        var token = tokenHandler.CreateToken(securityTokenDescriptor);
        return tokenHandler.WriteToken(token);
    }

    public static bool ValidateToken(string token, out IDictionary<string, object> payload)
    {
        payload = null;

        if (string.IsNullOrEmpty(Secret))
        {
            throw new InvalidOperationException("JWT Secret is not configured.");
        }

        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.UTF8.GetBytes(Secret);

        try
        {
            var validationParameters = new TokenValidationParameters
            {
                ValidateIssuer = false,
                ValidateAudience = false,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(key),
                ClockSkew = TimeSpan.Zero
            };

            var principal = tokenHandler.ValidateToken(token, validationParameters, out SecurityToken validatedToken);

            if (validatedToken is JwtSecurityToken jwtToken)
            {
                // Deserialize full payload to preserve nested structures
                var jsonPayload = jwtToken.Payload.SerializeToJson();
                payload = JsonConvert.DeserializeObject<Dictionary<string, object>>(jsonPayload);
                return true;
            }

            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Token validation failed: {ex.Message}");
            return false;
        }
    }}

