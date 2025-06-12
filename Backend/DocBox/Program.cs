using DocBox.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Text;
using System.Net.Mail;
using Microsoft.Extensions.FileProviders;


var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
JwtManager.Initialize(builder.Configuration);
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "DocBox API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "Please enter JWT with Bearer prefix in the format 'Bearer {token}'",
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        BearerFormat = "JWT",
        Scheme = "Bearer"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            new string[] { }
        }
    });
});

// CORS Policy Configuration
builder.Services.AddCors(options =>
{
    //options.AddPolicy("AllowSpecificOrigin", policy =>
    //{
    //    policy.WithOrigins("http://127.0.0.1:5500") // Your frontend origin
    //          .AllowAnyHeader()
    //          .AllowAnyMethod();
    //});
    options.AddPolicy("AllowAll", builder =>
    {
        builder.WithOrigins("http://127.0.0.1:5500", "http://localhost:80", "http://localhost:4200") // Frontend and Docker origins
               .AllowAnyHeader()
               .AllowAnyMethod()
               .AllowCredentials();
    });
});

builder.Services.AddMemoryCache();






builder.Services.AddHostedService<BackupService>();




// DB Connection
builder.Services.AddDbContext<DocboxContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("docbox_db")));

var jwtSecret = builder.Configuration.GetValue<string>("JwtSettings:Secret");
var key = Encoding.ASCII.GetBytes(jwtSecret);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
}).AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false; // Disable if you are using HTTP for local testing
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = "DocBox",
        ValidAudience = "DocBox",
        IssuerSigningKey = new SymmetricSecurityKey(key)
    };

    options.Events = new JwtBearerEvents
    {
        OnAuthenticationFailed = context =>
        {
            Console.WriteLine($"Authentication failed: {context.Exception.Message}");
            return Task.CompletedTask;
        },
        OnTokenValidated = context =>
        {
            Console.WriteLine("Token validated successfully.");
            return Task.CompletedTask;
        }
    };
});

// SMTP configuration
builder.Services.AddTransient<EmailService>();
builder.Services.AddTransient<SmtpClient>(provider =>
{
    var configuration = provider.GetRequiredService<IConfiguration>();
    var smtpClient = new SmtpClient(configuration["EmailSettings:SMTPHost"])
    {
        Port = int.Parse(configuration["EmailSettings:SMTPPort"]),
        Credentials = new System.Net.NetworkCredential(configuration["EmailSettings:SMTPUser"], configuration["EmailSettings:SMTPPass"]),
        EnableSsl = true
    };
    return smtpClient;
});

// Register services with DI
builder.Services.AddScoped<RegistrationService>(provider =>
{
    var context = provider.GetRequiredService<DocboxContext>();
    var smtpClient = provider.GetRequiredService<SmtpClient>();
    return new RegistrationService(context, jwtSecret, smtpClient);
});

var app = builder.Build();


if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
        Path.Combine(Directory.GetCurrentDirectory(), "UserProfiles")),
    RequestPath = "/UserProfiles"
});

//app.UseCors("AllowSpecificOrigin");
app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
//var backupService = app.Services.GetService<BackupService>();
//if (backupService != null)
//{

//    backupService.PerformBackup().Wait();
//}
app.Run();
