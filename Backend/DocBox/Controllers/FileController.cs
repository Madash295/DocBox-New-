using DocBox.Models;
using DocBox.Models.CallbackRequest;
using DocBox.Models.FileOperations;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Newtonsoft.Json;
using System.IO.Compression;
using System.Security.Claims;
using System.Text;

using System.Text.RegularExpressions;
using Tesseract;
using DocumentFormat.OpenXml.Packaging;

using DocumentFormat.OpenXml.Spreadsheet;
using FileSharing = DocBox.Models.FileSharing;
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Cors;
using UglyToad.PdfPig;
using FuzzySharp;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp;
using UglyToad.PdfPig.XObjects;
using DocumentFormat.OpenXml.InkML;
using DiffPlex.DiffBuilder.Model;
using DiffPlex.DiffBuilder;
using DiffPlex;
using System.Security.Cryptography;
using System.IO;


namespace DocBox.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [EnableCors("AllowAll")]
    [Authorize]
    public class FileController : ControllerBase
    {
        private readonly DocboxContext _context;
        private readonly string[] _allowedExtensions = new[]
        {
            ".docx", ".doc", ".odt", ".rtf", ".txt", ".pdf",
            ".xlsx", ".xls", ".ods", ".csv",
            ".pptx", ".ppt", ".odp", ".jpg", ".jpeg", ".png", ".bmp", ".gif"
        };
        private readonly IMemoryCache _memoryCache;
        private readonly IConfiguration _configuration;

        public FileController(DocboxContext context, IMemoryCache memoryCache, IConfiguration configuration)
        {
            _context = context;
            _memoryCache = memoryCache;
            _configuration = configuration;
        }


        #region Helper Methods
        private string GetHumanReadableFileSize(long sizeInBytes)
        {
            string[] sizeUnits = { "B", "KB", "MB", "GB", "TB" };
            double size = sizeInBytes;
            int unitIndex = 0;

            while (size >= 1024 && unitIndex < sizeUnits.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            return $"{size:0.##} {sizeUnits[unitIndex]}";
        }
        private string GetFormattedLastModified(DateTime lastModified)
        {
            var now = DateTime.Now;
            var timeSince = now - lastModified;

            if (timeSince.TotalMinutes < 1)
            {
                return "Just now";
            }
            if (timeSince.TotalHours < 1)
            {
                var minutes = (int)timeSince.TotalMinutes;
                return $"{minutes} minute{(minutes > 1 ? "s" : "")} ago";
            }
            if (timeSince.TotalHours < 24)
            {
                var hours = (int)timeSince.TotalHours;
                return $"{hours} hour{(hours > 1 ? "s" : "")} ago";
            }
            if (timeSince.TotalDays < 2)
            {
                return "Yesterday";
            }
            if (timeSince.TotalDays < 7)
            {
                var days = (int)timeSince.TotalDays;
                return $"{days} day{(days > 1 ? "s" : "")} ago";
            }

            return lastModified.ToString("dd-MM-yyyy HH:mm");
        }
        private async Task<User> GetAuthenticatedUserAsync()
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrEmpty(userIdClaim))
            {
                return null;
            }

            if (!int.TryParse(userIdClaim, out int userId))
            {
                return null;
            }

            var user = await _context.Users
                .Include(u => u.Company)
                .FirstOrDefaultAsync(u => u.UserId == userId);

            return user;
        }

        private string GetUserFolderPath(User user)
        {
            if (user == null || user.Company == null || user.Company.CompanyName == null || user.Email == null)
            {
                throw new ArgumentNullException("User, Company, CompanyName, or Email is null");
            }

            var userFolderPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", user.Company.CompanyName, user.Email);

            if (!Directory.Exists(userFolderPath))
            {
                Directory.CreateDirectory(userFolderPath);
            }

            return userFolderPath;
        }

        //private string GenerateDocumentKey(string fullPath,int ownerId)
        //{

        //    //return Convert.ToBase64String(Encoding.UTF8.GetBytes(fullPath));
        //    //// Get the last write time ticks of the file
        //    //var lastWriteTicks = System.IO.File.Exists(fullPath)
        //    //    ? System.IO.File.GetLastWriteTimeUtc(fullPath).Ticks
        //    //    : DateTime.UtcNow.Ticks;

        //    //// Combine the file path and timestamp to generate a unique key
        //    //var keyString = $"{fullPath}_{lastWriteTicks}";
        //    //return Convert.ToBase64String(Encoding.UTF8.GetBytes(keyString));


        //        var keyString = $"{ownerId}_{fullPath}";
        //        return Convert.ToBase64String(Encoding.UTF8.GetBytes(keyString));

        //}

        //private string GenerateDocumentKey(string fullPath, int ownerId, int version)
        //{
        //    var versionedPath = $"{fullPath}?version={version}";
        //    return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ownerId}_{versionedPath}"));
        //}
        private string GenerateDocumentKey(string relativePath, int ownerId, int version)
        {
            var sanitizedPath = Regex.Replace(relativePath, @"[^a-zA-Z0-9\-_.]", "_");
            var versionedPath = $"{sanitizedPath}?version={version}";
            var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ownerId}_{versionedPath}"));

            
            return base64.TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }



        private bool IsValidDocumentKey(string key)
        {
            return Regex.IsMatch(key, @"^[a-zA-Z0-9\-_]+$");
        }

        private string? GetFileType(string extension)
        {
            return extension.ToLower() switch
            {
                ".docx" => "docx",
                ".doc" => "doc",
                ".xlsx" => "xlsx",
                ".pptx" => "pptx",
                ".ppt" => "ppt",
                ".pdf" => "pdf",
                ".txt" => "txt",
                ".csv" => "csv",
                _ => null
            };
        }

        private string GetDocumentType(string fileType)
        {
            return fileType switch
            {
                "docx" => "text",
                "xlsx" => "cell",
                "pptx" => "presentation",
                _ => "text"
            };
        }

        private string SanitizeVersionFolderName(string relativeFilePath)
        {
          
            var safePath = relativeFilePath
            .Replace(Path.DirectorySeparatorChar.ToString(), "__")
            .Replace(Path.AltDirectorySeparatorChar.ToString(), "__");

            var invalidChars = Path.GetInvalidFileNameChars();
            return new string(safePath
                .Select(c => invalidChars.Contains(c) ? '_' : c)
                .ToArray());
        }






        private bool IsValidFileName(string fileName)
        {

            return !fileName.Contains("..") && !Path.GetInvalidFileNameChars().Any(c => fileName.Contains(c));
        }

        #endregion


        #region ListUsers Endpoint
        [HttpGet("list-users")]
        public async Task<IActionResult> ListUsers()
        {
            try
            {
                var currentUser = await GetAuthenticatedUserAsync();
                if (currentUser == null)
                {
                    return Unauthorized("User not authenticated.");
                }

                var users = await _context.Users
                    .Include(u => u.Company)
                    .Where(u => u.CompanyId == currentUser.CompanyId)
                    .Select(u => new
                    {
                        UserId = u.UserId,
                        Username = u.Username,
                        Email = u.Email,
                        Role = u.Role,
                        CompanyName = u.Company != null ? u.Company.CompanyName : "No Company", 
                        CreatedAt = u.CreatedAt.HasValue ? u.CreatedAt.Value.ToString("dd-MM-yy") : "N/A" 
                    })
                    .ToListAsync();

                return Ok(users);
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, $"An error occurred: {ex.Message}");
            }

         
        }
        #endregion



        #region Create File Endpoint
        [HttpPost("create-file")]
        public async Task<IActionResult> CreateFile([FromBody] CreateFileRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FileType) || string.IsNullOrWhiteSpace(request.FileName))
            {
                return BadRequest("Invalid request data.");
            }

            var fileExtension = request.FileType.ToLower() switch
            {
                "document" => ".docx",
                "excel" => ".xlsx",
                "ppt" => ".pptx",
                _ => null
            };

            if (fileExtension == null)
            {
                return BadRequest("Unsupported file type. Allowed types: document, excel, ppt.");
            }

            var sanitizedFileName = Path.GetFileNameWithoutExtension(request.FileName);
            if (string.IsNullOrEmpty(sanitizedFileName))
            {
                return BadRequest("Invalid file name.");
            }

            sanitizedFileName += fileExtension;
            if (!IsValidFileName(sanitizedFileName))
            {
                return BadRequest("Invalid file name.");
            }

            var user = await GetAuthenticatedUserAsync();
            if (user == null)
            {
                return Unauthorized("User not found.");
            }

            var userFolderPath = GetUserFolderPath(user);
            var targetDirectory = string.IsNullOrEmpty(request.Path)
                ? userFolderPath
                : Path.Combine(userFolderPath, request.Path);

            targetDirectory = Path.GetFullPath(targetDirectory);
            if (!targetDirectory.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Invalid path specified.");
            }

            if (!Directory.Exists(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            var fullPath = Path.Combine(targetDirectory, sanitizedFileName);
            if (System.IO.File.Exists(fullPath))
            {
                return BadRequest("A file with the same name already exists.");
            }

            try
            {
                using (var stream = new FileStream(fullPath, FileMode.CreateNew)) { }

                
                var relativeFilePath = Path.GetRelativePath(userFolderPath, fullPath);
                var versionFolderName = SanitizeVersionFolderName(relativeFilePath);
                var versionFolder = Path.Combine(userFolderPath, "versions", versionFolderName);
                Directory.CreateDirectory(versionFolder);


                var originalExtension = Path.GetExtension(sanitizedFileName);
                var versionedFilePath = Path.Combine(versionFolder, $"1{originalExtension}");
                System.IO.File.Copy(fullPath, versionedFilePath, true);


                var changesZipPath = Path.Combine(versionFolder, "1-changes.zip");
                using (var zip = ZipFile.Open(changesZipPath, ZipArchiveMode.Create)) { }

                Console.WriteLine($"Empty changes.zip created: {changesZipPath}");
               
                var documentKey = GenerateDocumentKey(relativeFilePath,user.UserId,1);
                var keyFilePath = Path.Combine(versionFolder, "1-key.txt");
                System.IO.File.WriteAllText(keyFilePath, documentKey);
                Console.WriteLine($"Document key saved: {keyFilePath}");

               
                var newVersion = new Models.FileVersion
                {
                    FilePath = Path.GetRelativePath(userFolderPath, fullPath),
                    Version = 1,
                    Created = DateTime.UtcNow,
                    Content = await System.IO.File.ReadAllBytesAsync(fullPath),
                    UserId = user.UserId
                };

                _context.FileVersions.Add(newVersion);
                await _context.SaveChangesAsync();

                return Ok(new { Message = "File created successfully.", FilePath = Path.GetRelativePath(userFolderPath, fullPath) });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating file: {ex.Message}");
                return StatusCode(500, "Internal server error during file creation.");
            }
        }




        #endregion

        #region Open File Endpoint

        [HttpGet("open-viewfile")]
        public async Task<IActionResult> OpenviewFile([FromQuery] string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return BadRequest("File path is required.");
            }

            var user = await GetAuthenticatedUserAsync();
            if (user == null)
            {
                return Unauthorized("User not found.");
            }

            var userFolderPath = GetUserFolderPath(user);
            var fullPath = Path.Combine(userFolderPath, path);

            fullPath = Path.GetFullPath(fullPath);
            if (!fullPath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Invalid file path.");
            }

            if (!System.IO.File.Exists(fullPath))
            {
                return NotFound("File does not exist.");
            }

            try
            {
                var fileInfo = new FileInfo(fullPath);
                var fileType = GetFileType(fileInfo.Extension);

                if (fileType == null)
                {
                    return BadRequest("Unsupported file type.");
                }

                var hostUrl = $"{Request.Scheme}://{Request.Host}";
                var relativePath = Path.GetRelativePath(userFolderPath, fullPath);
                var latestVersion = await _context.FileVersions
            .Where(v => v.FilePath == relativePath)
            .MaxAsync(v => (int?)v.Version) ?? 1;
                var fileVersion = await _context.FileVersions
               .Where(v => v.FilePath == relativePath && v.UserId == user.UserId)
               .OrderByDescending(v => v.Version)
               .FirstOrDefaultAsync();

                if (fileVersion != null)
                {
                    await LogFileAccess(fileVersion.Id, user.UserId, "View");
                }
                var documentKey = GenerateDocumentKey(relativePath, user.UserId, latestVersion);



                var cacheEntryOptions = new MemoryCacheEntryOptions()
                    .SetAbsoluteExpiration(TimeSpan.FromMinutes(15));

                _memoryCache.Set(documentKey, new { userId = user.UserId, filePath = path, ownerId = user.UserId, version = latestVersion }, cacheEntryOptions);


                var downloadToken = GenerateDownloadToken(path, user.UserId);

                var document = new Dictionary<string, object>
                {
                    ["fileType"] = fileType,
                    ["key"] = documentKey, // Use the generated key
                    ["title"] = fileInfo.Name,
                    ["filePath"] = path,
                    ["url"] = $"{hostUrl}/api/File/files/{Uri.EscapeDataString(path)}?token={downloadToken}",
                    ["permissions"] = new Dictionary<string, object>
                    {
                        ["edit"] = false,
                        


                    }
                };

                var editorConfig = new Dictionary<string, object>
                {
                    ["callbackUrl"] = $"{hostUrl}/api/File/save",
                    ["user"] = new Dictionary<string, object>
                    {
                        ["id"] = user.UserId.ToString(),
                        ["name"] = user.Username
                    },
                    ["customization"] = new Dictionary<string, object>
                    {
                        ["chat"] = true,
                        ["comments"] = true,
                        ["zoom"] = 100
                    }
                };

                var documentType = GetDocumentType(fileType);


                var tokenPayload = new Dictionary<string, object>
                {
                    ["filePath"] = path,
                    ["userId"] = user.UserId,
                    ["documentType"] = documentType,
                    ["document"] = document,
                    ["editorConfig"] = editorConfig,
                    ["exp"] = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds()
                };


                var token = JwtManager.Encode(tokenPayload);


                document["token"] = token;
                editorConfig["token"] = token;

                var documentData = new Dictionary<string, object>
                {
                    ["type"] = "desktop",
                    ["document"] = document,
                    ["editorConfig"] = editorConfig,
                    ["documentType"] = documentType
                };

                Console.WriteLine($"documentData: {JsonConvert.SerializeObject(documentData)}");

                return Ok(new
                {
                    token = token,
                    documentData = documentData
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error opening file: {ex.Message}");
                return StatusCode(500, "Internal server error while opening the file.");
            }
        }








        [HttpGet("open-file")]
        public async Task<IActionResult> OpenFile([FromQuery] string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return BadRequest("File path is required.");
            }

            var user = await GetAuthenticatedUserAsync();
            if (user == null)
            {
                return Unauthorized("User not found.");
            }

            var userFolderPath = GetUserFolderPath(user);
            var fullPath = Path.Combine(userFolderPath, path);

            fullPath = Path.GetFullPath(fullPath);
            if (!fullPath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Invalid file path.");
            }

            if (!System.IO.File.Exists(fullPath))
            {
                return NotFound("File does not exist.");
            }

            try
            {
                var fileInfo = new FileInfo(fullPath);
                var fileType = GetFileType(fileInfo.Extension);

                if (fileType == null)
                {
                    return BadRequest("Unsupported file type.");
                }

                var hostUrl = $"{Request.Scheme}://{Request.Host}";
                var relativePath = Path.GetRelativePath(userFolderPath, fullPath);
                var latestVersion = await _context.FileVersions
            .Where(v => v.FilePath == relativePath)
            .MaxAsync(v => (int?)v.Version) ?? 1;
              


                var documentKey = GenerateDocumentKey(relativePath, user.UserId, latestVersion);
                var fileVersion = await _context.FileVersions
            .Where(v => v.FilePath == relativePath && v.UserId == user.UserId)
            .OrderByDescending(v => v.Version)
            .FirstOrDefaultAsync();

                if (fileVersion != null)
                {
                    await LogFileAccess(fileVersion.Id, user.UserId, "Edit");
                }


                var cacheEntryOptions = new MemoryCacheEntryOptions()
                    .SetAbsoluteExpiration(TimeSpan.FromMinutes(15));

                _memoryCache.Set(documentKey, new { userId = user.UserId, filePath = path ,ownerId=user.UserId,version=latestVersion}, cacheEntryOptions);


                var downloadToken = GenerateDownloadToken(path, user.UserId);

                var document = new Dictionary<string, object>
                {
                    ["fileType"] = fileType,
                    ["key"] = documentKey, // Use the generated key
                    ["title"] = fileInfo.Name,
                    ["filePath"] = path,
                    ["url"] = $"{hostUrl}/api/File/files/{Uri.EscapeDataString(path)}?token={downloadToken}",
                    ["permissions"] = new Dictionary<string, object>
                    {
                        ["edit"] = true,
                      


                    }
                };

                var editorConfig = new Dictionary<string, object>
                {
                    ["callbackUrl"] = $"{hostUrl}/api/File/save",
                    ["user"] = new Dictionary<string, object>
                    {
                        ["id"] = user.UserId.ToString(),
                        ["name"] = user.Username
                    },
                    ["customization"] = new Dictionary<string, object>
                    {
                        ["chat"] = true,
                        ["comments"] = true,
                        ["zoom"] = 100
                    }
                };

                var documentType = GetDocumentType(fileType);


                var tokenPayload = new Dictionary<string, object>
                {
                    ["filePath"] = path,
                    ["userId"] = user.UserId,
                    ["documentType"] = documentType,
                    ["document"] = document,
                    ["editorConfig"] = editorConfig,
                    ["exp"] = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds()
                };


                var token = JwtManager.Encode(tokenPayload);


                document["token"] = token;
                editorConfig["token"] = token;

                var documentData = new Dictionary<string, object>
                {
                    ["type"] = "desktop",
                    ["document"] = document,
                    ["editorConfig"] = editorConfig,
                    ["documentType"] = documentType
                };

                Console.WriteLine($"documentData: {JsonConvert.SerializeObject(documentData)}");

                return Ok(new
                {
                    token = token,
                    documentData = documentData
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error opening file: {ex.Message}");
                return StatusCode(500, "Internal server error while opening the file.");
            }
        }

        [HttpGet("open-shared-file")]
        public async Task<IActionResult> OpenSharedFile([FromQuery] int fileSharingId)
        {
            try
            {
                // Validate input
                if (fileSharingId <= 0)
                {
                    return BadRequest("Invalid file sharing ID.");
                }

                // Get authenticated user
                var currentUser = await GetAuthenticatedUserAsync();
                if (currentUser == null)
                {
                    return Unauthorized("User not authenticated.");
                }

                // Retrieve file sharing record with related data
                var fileAccess = await _context.FileSharings
                    .Include(fs => fs.OwnerUser)
                        .ThenInclude(u => u.Company)
                    .Include(fs => fs.FileAccessControls)
                        .ThenInclude(fac => fac.AccessType)
                    .FirstOrDefaultAsync(fs => fs.FileSharingId == fileSharingId && fs.SharedWithUserId == currentUser.UserId);

                if (fileAccess == null)
                {
                    return StatusCode(403, "File not shared with you or does not exist.");
                }

                // Validate access control
                var accessControl = fileAccess.FileAccessControls.FirstOrDefault();
                if (accessControl == null)
                {
                    return StatusCode(403, "No access control found.");
                }

                // Check time restrictions if applicable
                var now = DateTime.UtcNow;
                if (accessControl.AccessType.RequiresTimeRestriction == true)
                {
                    if (accessControl.StartTime > now ||
                        (accessControl.EndTime.HasValue && accessControl.EndTime < now))
                    {
                        return StatusCode(403, "Access time has expired.");
                    }
                }

                // Get owner's directory structure
                var owner = fileAccess.OwnerUser;
                var ownerFolderPath = Path.Combine(
                    Directory.GetCurrentDirectory(),
                    "wwwroot",
                    owner.Company.CompanyName,
                    owner.Email
                );

                // Construct full path using owner's directory
                var fullPath = Path.Combine(ownerFolderPath, fileAccess.FilePath);

                // Normalize and validate path
                fullPath = Path.GetFullPath(fullPath);
                if (!fullPath.StartsWith(ownerFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest("Invalid file path configuration.");
                }

                // Verify file existence
                if (!System.IO.File.Exists(fullPath))
                {
                    return NotFound("File does not exist.");
                }

                // Prepare file information
                var fileInfo = new FileInfo(fullPath);
                var fileType = GetFileType(fileInfo.Extension);
                if (fileType == null)
                {
                    return BadRequest("Unsupported file type.");
                }

                // Generate secure access tokens
                var hostUrl = $"{Request.Scheme}://{Request.Host}";


                var latestVersion = await _context.FileVersions
           .Where(v => v.FilePath == fileAccess.FilePath && v.UserId == fileAccess.OwnerUserId)
           .MaxAsync(v => (int?)v.Version) ?? 1;
                var relativePath = Path.GetRelativePath(ownerFolderPath, fullPath);
                // Generate version-specific key
                var documentKey = GenerateDocumentKey(relativePath, fileAccess.OwnerUserId, latestVersion);

                var fileVersion = await _context.FileVersions
           .Where(v => v.FilePath == fileAccess.FilePath && v.UserId == fileAccess.OwnerUserId)
           .OrderByDescending(v => v.Version)
           .FirstOrDefaultAsync();

                string logAccessType = accessControl?.AccessType?.AccessName switch
                {
                    "Editor" => "Edit",
                    _ => "View"
                };
                await LogFileAccess(fileVersion.Id, currentUser.UserId, logAccessType);
                if (fileVersion != null)
                {
                    await LogFileAccess(fileVersion.Id, currentUser.UserId, "OpenShared");
                }

                // Store in cache with expiration
                _memoryCache.Set(documentKey, new
                {
                    userId = currentUser.UserId,
                    filePath = fileAccess.FilePath,
                    ownerId = owner.UserId,
                    version = latestVersion
                }, TimeSpan.FromMinutes(15));

                // Generate download token
                var downloadToken = GenerateDownloadToken(fileAccess.FilePath, currentUser.UserId);

                // Now use downloadToken safely
               
                var downloadUrl = $"{hostUrl}/api/File/shared-files/{fileAccess.FileSharingId}?token={downloadToken}";

                // Build document configuration
                var document = new Dictionary<string, object>
                {
                    ["fileType"] = fileType,
                    ["key"] = documentKey,
                    ["title"] = fileInfo.Name,
                    ["url"] = downloadUrl,  
                    ["permissions"] = GetAccessTypeDetails(accessControl.AccessType.AccessName)
                };

                // Configure editor settings
                var editorConfig = new Dictionary<string, object>
                {
                    ["callbackUrl"] = $"{hostUrl}/api/File/save",
                    ["user"] = new Dictionary<string, object>
                    {
                        ["id"] = currentUser.UserId.ToString(),
                        ["name"] = currentUser.Username
                    },
                    ["customization"] = new Dictionary<string, object>
                    {
                        ["chat"] = false,
                        ["comments"] = false,
                        ["zoom"] = 100
                    }
                };

                // Generate JWT token
                var documentType = GetDocumentType(fileType);
                var tokenPayload = new Dictionary<string, object>
                {
                    ["filePath"] = fileAccess.FilePath,
                    ["userId"] = currentUser.UserId,
                    ["ownerId"] = owner.UserId,
                    ["documentType"] = documentType,
                    ["document"] = document,
                    ["editorConfig"] = editorConfig,
                    ["exp"] = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds()
                };

                var token = JwtManager.Encode(tokenPayload);

                if (accessControl?.AccessType.AccessName == "ViewOnce")
                {
                    // Check if temporary revocation flag exists
                    var cacheKey = $"viewonce_{fileSharingId}";
                    if (_memoryCache.TryGetValue(cacheKey, out _))
                    {
                        _context.FileAccessControls.Remove(accessControl);
                        _context.FileSharings.Remove(fileAccess);
                        await _context.SaveChangesAsync();
                        return StatusCode(403, "This single-use link has already been accessed");
                       
                    }

                   
                    _memoryCache.Set(cacheKey, true, TimeSpan.FromMinutes(5));

                   
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromMinutes(0.5)); // Allow time for download
                        _context.FileAccessControls.Remove(accessControl);
                        _context.FileSharings.Remove(fileAccess);
                        await _context.SaveChangesAsync();
                    });
                }
                // Final response
                return Ok(new
                {
                    token = token,
                    documentData = new Dictionary<string, object>
                    {
                        ["type"] = "desktop",
                        ["document"] = document,
                        ["editorConfig"] = editorConfig,
                        ["documentType"] = documentType
                    }
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error opening shared file: {ex.Message}");
                return StatusCode(500, "Internal server error while opening the shared file.");
            }
        }




        #endregion



        #region FileVersion  Endpoint

       
        [HttpGet("history")]
        public async Task<IActionResult> GetFileHistory([FromQuery] string filePath)
        {
            var user = await GetAuthenticatedUserAsync();
            if (user == null) return Unauthorized("User not found.");

            var userFolderPath = GetUserFolderPath(user);
            var versionFolderName = SanitizeVersionFolderName(filePath);
            var versionFolder = Path.Combine(userFolderPath, "versions", versionFolderName);
            var originalExtension = Path.GetExtension(filePath);

            if (!Directory.Exists(versionFolder))
            {
                return Ok(new { history = new List<object>(), currentVersion = 1 });
            }

            // Get version files safely
            var versionFiles = new List<(string Path, int Version)>();
            foreach (var file in Directory.GetFiles(versionFolder, $"*{originalExtension}"))
            {
                var fileName = Path.GetFileNameWithoutExtension(file);
                if (int.TryParse(fileName, out int version))
                {
                    versionFiles.Add((file, version));
                }
                else
                {
                    Console.WriteLine($"Skipping invalid version file: {file}");
                }
            }

            var orderedVersions = versionFiles
                .OrderBy(v => v.Version)
                .Select(v => new
                {
                    created = System.IO.File.GetLastWriteTime(v.Path).ToString("yyyy-MM-dd HH:mm:ss"),
                    key = Path.GetFileName(v.Path),
                    user = new { id = user.UserId.ToString(), name = user.Username },
                    version = v.Version,
                    changesPath = Path.Combine(versionFolder, $"{v.Version}-changes.zip")
                })
                .ToList();

            return Ok(new
            {
                history = orderedVersions.Select(v => new
                {
                    v.created,
                    v.key,
                    v.user,
                    v.version,
                    changes = System.IO.File.Exists(v.changesPath)
                        ? GetChangeSummary(v.changesPath)
                        : null
                }),
                currentVersion = orderedVersions.LastOrDefault()?.version ?? 1
            });
        }
        private object GetVersionChanges(int version, string versionFolder)
        {
            var changesPath = Path.Combine(versionFolder, $"{version}-changes.zip");
            if (!System.IO.File.Exists(changesPath)) return null;

            return new
            {
                documentSha256 = ComputeFileHash(changesPath),
                changesCount = GetZipEntryCount(changesPath)
            };
        }

        private string ComputeFileHash(string path)
        {
            using var sha256 = SHA256.Create();
            using var stream = System.IO.File.OpenRead(path);
            return BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", "").ToLower();
        }

        private int GetZipEntryCount(string zipPath)
        {
            using var zip = ZipFile.OpenRead(zipPath);
            return zip.Entries.Count;
        }

        private object GetChangeSummary(string changesPath)
        {
            try
            {
                if (!System.IO.File.Exists(changesPath)) return null;

                using var zip = ZipFile.OpenRead(changesPath);
                var entry = zip.GetEntry("diff.txt");

                if (entry == null) return null;

                using var reader = new StreamReader(entry.Open());
                var diffContent = reader.ReadToEnd();

                return new
                {
                    count = diffContent.Split('\n')
                        .Count(l => l.StartsWith("+") || l.StartsWith("-"))
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error getting change summary: {ex}");
                return null;
            }
        }

        [HttpGet("history-data")]
        public async Task<IActionResult> GetFileHistoryData([FromQuery] string filePath, [FromQuery] int version)
        {
            var user = await GetAuthenticatedUserAsync();
            if (user == null) return Unauthorized("User not authenticated.");

            var userFolderPath = GetUserFolderPath(user);
            var versionFolderName = SanitizeVersionFolderName(filePath);
            var versionFolder = Path.Combine(userFolderPath, "versions", versionFolderName);
            var originalExtension = Path.GetExtension(filePath);

            // Get version files with proper parsing
            var versionFiles = Directory.GetFiles(versionFolder, $"*{originalExtension}")
                .Select(f => {
                    var fileName = Path.GetFileNameWithoutExtension(f);
                    return int.TryParse(fileName, out int ver) ? new { Path = f, Version = ver } : null;
                })
                .Where(f => f != null)
                .OrderBy(f => f.Version)
                .ToList();

            var currentVersion = versionFiles.FirstOrDefault(f => f.Version == version);
            if (currentVersion == null) return NotFound("Version not found");

            // Generate proper OnlyOffice-style key
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var documentKey = $"{user.UserId}_{Path.GetFileNameWithoutExtension(filePath)}{version}{originalExtension}{timestamp}";

            // Generate previous version data
            object previous = null;
            var prevVersion = versionFiles.LastOrDefault(f => f.Version < version);
            if (prevVersion != null)
            {
                var prevTimestamp = DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeMilliseconds();
                previous = new
                {
                    fileType = "docx",
                    key = $"{user.UserId}_{Path.GetFileNameWithoutExtension(filePath)}{prevVersion.Version}{originalExtension}{prevTimestamp}",
                    url = $"{Request.Scheme}://{Request.Host}/api/File/previous-version?documentPath={Uri.EscapeDataString(filePath)}&version={prevVersion.Version}"
                };
            }

            // Generate JWT token
            var tokenPayload = new Dictionary<string, object>
            {
                ["filePath"] = filePath,
                ["version"] = version,
                ["userId"] = user.UserId,
                ["exp"] = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds()
            };
            var token = JwtManager.Encode(tokenPayload);

            return Ok(new
            {
                fileType = "docx",
                version = currentVersion.Version,
                key = documentKey,
                url = $"{Request.Scheme}://{Request.Host}/api/File/files/{Uri.EscapeDataString(filePath)}?version={version}",
                changesUrl = $"{Request.Scheme}://{Request.Host}/api/File/changes?filePath={Uri.EscapeDataString(filePath)}&version={version}",
                previous,
                token
            });
        }

        // In FileController class
        private string GenerateVersionFileName(int version, string originalExtension)
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return $"{version}{originalExtension}{timestamp}";
        }

        private string GenerateHistoryKey(string sanitizedPath, int version, string originalExtension)
        {
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return $"{sanitizedPath}{version}{originalExtension}{timestamp}";
        }
        [HttpGet("previous-version")]
        [AllowAnonymous]
        public async Task<IActionResult> GetPreviousVersion(
     [FromQuery] string documentPath,  // Original document path (e.g., "documents/report.docx")
     [FromQuery] int version,
     [FromQuery] string token)
        {
            try
            {
                // Validate inputs
                if (string.IsNullOrWhiteSpace(documentPath)) return BadRequest("Document path required");
                if (version <= 0) return BadRequest("Invalid version number");
                if (string.IsNullOrWhiteSpace(token)) return Unauthorized("Missing token");

                // Validate token
                if (!JwtManager.ValidateToken(token, out var claims))
                    return Unauthorized("Invalid or expired token");

                // Verify claims match requested document
                if (!claims.TryGetValue("filePath", out var tokenPath) ||
                    !claims.TryGetValue("userId", out var userId) ||
                    tokenPath.ToString() != documentPath)
                {
                    return Unauthorized("Token doesn't match document");
                }

                // Get user with company info
                var user = await _context.Users
                    .Include(u => u.Company)
                    .FirstOrDefaultAsync(u => u.UserId == int.Parse(userId.ToString()));

                if (user?.Company == null) return Unauthorized("Invalid user account");

                // Construct version path from original document path
                var userFolder = GetUserFolderPath(user);
                var versionFolder = Path.Combine(
                    userFolder,
                    "versions",
                    Path.GetFileNameWithoutExtension(documentPath));

                var originalExtension = Path.GetExtension(documentPath);
                var versionFile = Path.Combine(versionFolder, $"{version}{originalExtension}");

                if (!System.IO.File.Exists(versionFile))
                    return NotFound($"Version {version} not found for {documentPath}");

                return PhysicalFile(versionFile, GetContentType(documentPath));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Version retrieval error: {ex}");
                return StatusCode(500, "Internal server error");
            }
        }

        [HttpPost("restore-version")]
        public async Task<IActionResult> RestoreVersion([FromQuery] string filePath, [FromQuery] int version)
        {
            var user = await GetAuthenticatedUserAsync();
            if (user == null) return Unauthorized("User not found.");

            var userFolderPath = GetUserFolderPath(user);
            var fullFilePath = Path.Combine(userFolderPath, filePath);
            var originalExtension = Path.GetExtension(fullFilePath); // Includes the dot
            var versionFolderName = SanitizeVersionFolderName(filePath);
            var versionFolder = Path.Combine(userFolderPath, "versions", versionFolderName);

            if (!Directory.Exists(versionFolder))
            {
                return NotFound("No version history found.");
            }

            // Corrected version file path
            var versionFile = Path.Combine(versionFolder, $"{version}{originalExtension}");

            if (!System.IO.File.Exists(versionFile))
            {
                return NotFound($"Requested version {version} not found.");
            }

            try
            {
                // Restore the file
                System.IO.File.Copy(versionFile, fullFilePath, true);

                // Get new version number
                var latestVersion = await _context.FileVersions
                    .Where(v => v.FilePath == filePath)
                    .MaxAsync(v => (int?)v.Version) ?? 0;

                int newVersionNumber = latestVersion + 1;

                // Create new version
                var newVersionPath = Path.Combine(versionFolder, $"{newVersionNumber}{originalExtension}");
                System.IO.File.Copy(fullFilePath, newVersionPath, true);

                // Generate new key
                var newDocumentKey = GenerateDocumentKey(filePath, user.UserId, newVersionNumber);
                System.IO.File.WriteAllText(
                    Path.Combine(versionFolder, $"{newVersionNumber}-key.txt"),
                    newDocumentKey
                );

                // Update database
                _context.FileVersions.Add(new Models.FileVersion
                {
                    FilePath = filePath,
                    Version = newVersionNumber,
                    Created = DateTime.UtcNow,
                    Content = await System.IO.File.ReadAllBytesAsync(fullFilePath),
                    UserId = user.UserId
                });

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    message = "Version restored successfully",
                    currentVersion = newVersionNumber
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Restoration error: {ex.Message}");
                return StatusCode(500, "Error restoring version");
            }
        }




        private async Task<List<object>> GetFileHistoryList(string filePath, string userFolderPath)
        {
            var versionFolder = Path.Combine(userFolderPath, "versions", Path.GetFileNameWithoutExtension(filePath));
            if (!Directory.Exists(versionFolder))
            {
                return new List<object>();
            }

            var user = await GetAuthenticatedUserAsync();

            return Directory.GetFiles(versionFolder, "*.bak")
                .OrderBy(f => f)
                .Select((file, index) => new
                {
                    created = System.IO.File.GetLastWriteTime(file).ToString("yyyy-MM-dd hh:mm tt"),
                    key = Path.GetFileName(file),
                    user = new
                    {
                        id = user.UserId.ToString(),
                        name = user.Username
                    },
                    version = index + 1
                })
                .ToList<object>();
        }

        [HttpGet("changes")]
        [Authorize] // Ensure the user is authenticated
        public async Task<IActionResult> GetChangesFile(
      [FromQuery] string filePath,
      [FromQuery] int version,
      [FromQuery] string file = "diff.txt")
        {
            try
            {
                Response.Headers.Append("Access-Control-Allow-Origin", "*");
                Response.Headers.Append("Access-Control-Expose-Headers", "Content-Disposition");

                if (string.IsNullOrWhiteSpace(filePath) || version <= 0)
                {
                    return BadRequest("Invalid file path or version.");
                }

                var user = await GetAuthenticatedUserAsync();
                if (user == null)
                {
                    return Unauthorized("User not authenticated.");
                }

                // Get user's folder and construct version path
                var userFolderPath = GetUserFolderPath(user);
                var versionFolderName = SanitizeVersionFolderName(filePath);
                var versionFolder = Path.Combine(userFolderPath, "versions", versionFolderName);

                // Build the path to the changes zip for the specified version
                var changesZipPath = Path.Combine(versionFolder, $"{version}-changes.zip");

                if (!System.IO.File.Exists(changesZipPath))
                {
                    return NotFound("Changes file not found.");
                }

                using var zip = ZipFile.OpenRead(changesZipPath);
                var entry = zip.GetEntry(file) ?? zip.GetEntry("diff.txt");

                if (entry == null)
                {
                    return NotFound("Diff file not found in the changes archive.");
                }

                var memory = new MemoryStream();
                using (var stream = entry.Open())
                {
                    await stream.CopyToAsync(memory);
                }
                memory.Position = 0;

                return File(memory, "text/plain", file);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error retrieving changes: {ex.Message}");
                return StatusCode(500, "Internal server error while retrieving changes.");
            }
        }



        #endregion

        #region Edit File Endpoint




        private string GenerateDownloadToken(string filePath, int userId)
        {
            var payload = new Dictionary<string, object>
    {
        { "filePath", filePath },
        { "userId", userId },
        { "exp", DateTimeOffset.UtcNow.AddMinutes(400).ToUnixTimeSeconds() }
    };
            return JwtManager.Encode(payload);
        }


        #endregion

        #region List Files Endpoint

        
        [HttpGet("list-files")]
        public async Task<IActionResult> ListFiles([FromQuery] string path)
        {
            try
            {
                var user = await GetAuthenticatedUserAsync();
                if (user == null)
                {
                    return Unauthorized("User not found.");
                }

                var userFolderPath = GetUserFolderPath(user);
                var fullPath = Path.GetFullPath(Path.Combine(userFolderPath, path ?? string.Empty));

                if (!fullPath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest("Access to the specified directory is not allowed.");
                }

                if (System.IO.File.Exists(fullPath))
                {
                    var fileInfo = new FileInfo(fullPath);
                    return Ok(new
                    {
                        Type = "File",
                        Name = fileInfo.Name,
                        Path = Path.GetRelativePath(userFolderPath, fullPath),
                        Size = GetHumanReadableFileSize(fileInfo.Length),
                        LastModified = GetFormattedLastModified(fileInfo.LastWriteTime)
                    });
                }

                if (Directory.Exists(fullPath))
                {
                    var directories = Directory.GetDirectories(fullPath)
                        .Where(d => !d.EndsWith("versions") && !d.EndsWith("trashed"))
                        .Select(d => new
                        {
                            Name = Path.GetFileName(d),
                            Path = Path.GetRelativePath(userFolderPath, d),
                            Type = "Folder",
                            Size = "—", // Folders don't have size
                            LastModified = GetFormattedLastModified(Directory.GetLastWriteTime(d))
                        });

                    var files = Directory.GetFiles(fullPath)
                        .Select(f => new
                        {
                            Name = Path.GetFileName(f),
                            Path = Path.GetRelativePath(userFolderPath, f),
                            Type = "File",
                            Size = GetHumanReadableFileSize(new FileInfo(f).Length),
                            LastModified = GetFormattedLastModified(System.IO.File.GetLastWriteTime(f))
                        });

                    var items = directories.Concat(files);
                    return Ok(new
                    {
                        Type = "Directory",
                        CurrentPath = Path.GetRelativePath(userFolderPath, fullPath),
                        Contents = items
                    });
                }

                return NotFound("The specified file or directory does not exist.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error listing files and directories: {ex.Message}");
                return StatusCode(500, "An error occurred while retrieving the directory contents.");
            }
        }


        #endregion

        #region Download File Endpoint

        [HttpGet("download")]
        public async Task<IActionResult> DownloadFile([FromQuery] string path)
        {
            var user = await GetAuthenticatedUserAsync();
            if (user == null)
            {
                return Unauthorized("User not found.");
            }

            var userFolderPath = GetUserFolderPath(user);
            var filePath = Path.Combine(userFolderPath, path ?? string.Empty);

            filePath = Path.GetFullPath(filePath);

            if (!filePath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Invalid file path.");
            }

            if (!System.IO.File.Exists(filePath))
            {
                return NotFound("File does not exist.");
            }

            try
            {
                var fileVersion = await _context.FileVersions
           .Where(v => v.FilePath == Path.GetRelativePath(userFolderPath, filePath))
           .OrderByDescending(v => v.Version)
           .FirstOrDefaultAsync();

                if (fileVersion != null)
                {
                    await LogFileAccess(fileVersion.Id, user.UserId, "Download");
                }
                var memory = new MemoryStream();
                using (var stream = new FileStream(filePath, FileMode.Open))
                {
                    await stream.CopyToAsync(memory);
                }
                memory.Position = 0;
                return File(memory, GetContentType(filePath), Path.GetFileName(filePath));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error downloading file: {ex.Message}");
                return StatusCode(500, "Internal server error during file download.");
            }
        }

        #endregion

        #region OnlyOffice Callback Endpoint
        [HttpPost("save")]
        [AllowAnonymous]
        public async Task<IActionResult> SaveFile()
        {
            try
            {
                var payload = await new StreamReader(Request.Body).ReadToEndAsync();
                Console.WriteLine($"Received Callback Payload: {payload}");

                var callbackData = JsonConvert.DeserializeObject<CallbackRequest>(payload);

                if (callbackData == null)
                {
                    Console.WriteLine("Invalid callback data.");
                    return BadRequest(new { error = 1, message = "Invalid callback data." });
                }

                if (callbackData.Status == 2)
                {
                    Console.WriteLine("Document saved.");
                    await ProcessSaveCallback(callbackData);

                }
                else if (callbackData.Status == 1)
                {
                    Console.WriteLine("Document editing started.");
                }
                else
                {
                    Console.WriteLine($"Unhandled status: {callbackData.Status}");
                }

                return Ok(new { error = 0 });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in SaveFile: {ex.Message}");
                return StatusCode(500, new { error = 1, message = $"Internal Server Error: {ex.Message}" });
            }
        }

        private async Task ProcessSaveCallback(CallbackRequest callbackData)
        {
            try
            {
                if (callbackData == null || string.IsNullOrEmpty(callbackData.Key))
                {
                    Console.WriteLine("Invalid callback data: missing document key.");
                    return;
                }

                if (!_memoryCache.TryGetValue(callbackData.Key, out dynamic mapping))
                {
                    Console.WriteLine("Invalid or expired document key.");
                    return;
                }

                int ownerId = mapping.ownerId ?? mapping.userId;
                Console.WriteLine("owner id" + ownerId);
                string filePath = mapping.filePath;

                var owner = await _context.Users.Include(u => u.Company).FirstOrDefaultAsync(u => u.UserId == ownerId);
                if (owner == null)
                {
                    Console.WriteLine("Owner not found.");
                    return;
                }

                var ownerFolderPath = GetUserFolderPath(owner);
                var fullPath = Path.Combine(ownerFolderPath, filePath);
                var relativeFilePath = Path.GetRelativePath(ownerFolderPath, fullPath);

                var versionFolderName = SanitizeVersionFolderName(relativeFilePath);
                var versionFolder = Path.Combine(ownerFolderPath, "versions", versionFolderName);

                Directory.CreateDirectory(versionFolder);

                int latestVersion = await _context.FileVersions
                    .Where(v => v.FilePath == relativeFilePath && v.UserId == ownerId)
                    .MaxAsync(v => (int?)v.Version) ?? 0;

                Console.WriteLine("LatestVersion" + latestVersion);

                int newVersionNumber = latestVersion + 1;
                Console.WriteLine("newversionnumber" + newVersionNumber);

                var originalExtension = Path.GetExtension(fullPath);
                var versionedFileName = $"{newVersionNumber}{originalExtension}";
                var versionedFilePath = Path.Combine(versionFolder, versionedFileName);


                var fileContent = await FetchFileContentAsync(callbackData.Url);
                await System.IO.File.WriteAllBytesAsync(versionedFilePath, fileContent);
                await System.IO.File.WriteAllBytesAsync(fullPath, fileContent);

                if (!string.IsNullOrEmpty(callbackData.ChangesUrl))
                {
                    string changesFilePath = Path.Combine(versionFolder, $"{newVersionNumber}-changes.zip");
                    try
                    {
                        var changesContent = await FetchFileContentAsync(callbackData.ChangesUrl);
                        await System.IO.File.WriteAllBytesAsync(changesFilePath, changesContent);

                        // Create new zip archive instead of opening existing
                        using (var zip = ZipFile.Open(changesFilePath, ZipArchiveMode.Update))
                        {
                            // Remove existing diff entry if exists
                            zip.GetEntry("diff.txt")?.Delete();

                            // Add generated diff
                            var prevVersionPath = Path.Combine(versionFolder, $"{newVersionNumber - 1}.bak");
                            if (System.IO.File.Exists(prevVersionPath))
                            {
                                var diffEntry = zip.CreateEntry("diff.txt");
                                using (var writer = new StreamWriter(diffEntry.Open()))
                                {
                                    var oldContent = await System.IO.File.ReadAllTextAsync(prevVersionPath);
                                    var newContent = await System.IO.File.ReadAllTextAsync(versionedFilePath);
                                    writer.Write(GenerateDiffContent(oldContent, newContent));
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error processing changes.zip: {ex.Message}");
                       
                        using (var zip = ZipFile.Open(changesFilePath, ZipArchiveMode.Update))
                        {
                            zip.CreateEntry("diff.txt").Open().Write(Encoding.UTF8.GetBytes("Diff unavailable"));
                        }
                    }
                }

                var newVersion = new Models.FileVersion
                {
                    FilePath =relativeFilePath,
                    Version = newVersionNumber,
                    Created = DateTime.UtcNow,
                    Content = fileContent,
                    UserId = owner.UserId
                };

                _context.FileVersions.Add(newVersion);
                await _context.SaveChangesAsync();

                var newDocumentKey = GenerateDocumentKey(relativeFilePath, owner.UserId,newVersionNumber);
                var keyFilePath = Path.Combine(versionFolder, $"{newVersionNumber}-key.txt");
                System.IO.File.WriteAllText(keyFilePath, newDocumentKey);
                var cacheEntryOptions = new MemoryCacheEntryOptions()
          .SetAbsoluteExpiration(TimeSpan.FromMinutes(15));



                _memoryCache.Set(newDocumentKey, new
                {
                    userId = mapping.userId,
                    filePath = relativeFilePath,
                    ownerId = ownerId,
                    version = newVersionNumber
                }, cacheEntryOptions);

                _memoryCache.Remove(callbackData.Key);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ProcessSaveCallback: {ex.Message}");

            }
        }


        private string GenerateDiffContent(string oldContent, string newContent)
        {
            var diffBuilder = new InlineDiffBuilder(new Differ());
            var diff = diffBuilder.BuildDiffModel(oldContent ?? "", newContent ?? "");

            var sb = new StringBuilder();
            foreach (var line in diff.Lines)
            {
                switch (line.Type)
                {
                    case ChangeType.Inserted:
                        sb.AppendLine("+ " + line.Text);
                        break;
                    case ChangeType.Deleted:
                        sb.AppendLine("- " + line.Text);
                        break;
                    default:
                        sb.AppendLine("  " + line.Text);
                        break;
                }
            }
            return sb.ToString();
        }







        private async Task<byte[]> FetchFileContentAsync(string fileUrl)
        {
            using var httpClient = new HttpClient();
            return await httpClient.GetByteArrayAsync(fileUrl);
        }


        

        #endregion

        #region Get File for OnlyOffice
        [HttpGet("files/{*filePath}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetFile(string filePath, [FromQuery] string token)
        {
            if (string.IsNullOrEmpty(token))
            {
                return Unauthorized("Token is missing.");
            }


            if (!JwtManager.ValidateToken(token, out var claims))
            {
                return Unauthorized("Invalid or expired token.");
            }


            if (!claims.TryGetValue("filePath", out var tokenFilePathObj) || !claims.TryGetValue("userId", out var userIdObj))
            {
                return Unauthorized("Invalid token.");
            }

            string tokenFilePath = tokenFilePathObj as string;
            if (tokenFilePath != filePath)
            {
                return Unauthorized("Invalid token for the requested file.");
            }

            if (!int.TryParse(userIdObj.ToString(), out int userId))
            {
                return Unauthorized("Invalid user ID in token.");
            }

            var user = await _context.Users
                .Include(u => u.Company)
                .FirstOrDefaultAsync(u => u.UserId == userId);
            if (user == null)
            {
                return Unauthorized("User not found for the given token.");
            }

            string rootPath = GetUserFolderPath(user);
            string fullPath = Path.Combine(rootPath, filePath);

            fullPath = Path.GetFullPath(fullPath);

            if (!fullPath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Invalid file path.");
            }

            if (!System.IO.File.Exists(fullPath))
            {
                return NotFound("File not found.");
            }

            var contentType = GetContentType(fullPath);
            return PhysicalFile(fullPath, contentType);
        }


        [HttpGet("shared-files/{fileSharingId}")]
        [AllowAnonymous]
        public async Task<IActionResult> GetSharedFile(int fileSharingId, [FromQuery] string token)
        {
            try
            {
                if (!JwtManager.ValidateToken(token, out var claims))
                {
                    return Unauthorized("Invalid or expired token.");
                }

                var userId = int.Parse(claims["userId"].ToString());
                var currentUser = await _context.Users.FindAsync(userId);
                if (currentUser == null) return Unauthorized("User not found.");

                var fileSharing = await _context.FileSharings
                    .Include(fs => fs.OwnerUser)
                        .ThenInclude(u => u.Company)
                    .Include(fs => fs.FileAccessControls)
                        .ThenInclude(fac => fac.AccessType)
                    .FirstOrDefaultAsync(fs => fs.FileSharingId == fileSharingId);

                if (fileSharing == null || fileSharing.SharedWithUserId != userId)
                {
                    return StatusCode(403, "File not shared with you.");
                }

                // Validate access control
                var accessControl = fileSharing.FileAccessControls.FirstOrDefault();
                if (accessControl == null)
                {
                    return StatusCode(403, "No access control found.");
                }

                // Check time restrictions
                var now = DateTime.UtcNow;
                if ((accessControl.AccessType.RequiresTimeRestriction ?? false) &&
                 (accessControl.StartTime > now ||
                 (accessControl.EndTime.HasValue && accessControl.EndTime < now)))
                {
                    return StatusCode(403, "Access time has expired.");
                }

                    // Get owner's directory
                    var ownerFolderPath = GetUserFolderPath(fileSharing.OwnerUser);
                var fullPath = Path.Combine(ownerFolderPath, fileSharing.FilePath);

                // Security check
                fullPath = Path.GetFullPath(fullPath);
                if (!fullPath.StartsWith(ownerFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest("Invalid file path configuration.");
                }

                if (!System.IO.File.Exists(fullPath))
                {
                    return NotFound("File does not exist.");
                }

                return PhysicalFile(fullPath, GetContentType(fullPath));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error retrieving shared file: {ex.Message}");
                return StatusCode(500, "Internal server error");
            }
        }



        #endregion

        #region Upload Files Endpoint

        [HttpPost("upload")]
        public async Task<IActionResult> UploadFiles(List<IFormFile> files, [FromQuery] string path)
        {
            if (files == null || files.Count == 0)
            {
                return BadRequest("No files were uploaded.");
            }

            if (string.IsNullOrEmpty(path))
            {
                return BadRequest("Target path is required.");
            }

            var user = await GetAuthenticatedUserAsync();
            if (user == null)
            {
                return Unauthorized();
            }

            var userFolderPath = GetUserFolderPath(user);
            var targetDirectory = Path.Combine(userFolderPath, path);

            if (!Directory.Exists(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }





            foreach (var file in files)
            {
                var originalFileName = file.FileName;
                var fileExtension = Path.GetExtension(originalFileName);
                var fileNameWithoutExtension = Path.GetFileNameWithoutExtension(originalFileName);
                var targetFilePath = Path.Combine(targetDirectory, originalFileName);

                // Handle duplicate files
                int counter = 1;
                while (System.IO.File.Exists(targetFilePath))
                {
                    var newFileName = $"{fileNameWithoutExtension}-({counter}){fileExtension}";
                    targetFilePath = Path.Combine(targetDirectory, newFileName);
                    counter++;
                }

                // Save the file
                using (var stream = new FileStream(targetFilePath, FileMode.Create))
                {
                    await file.CopyToAsync(stream);
                }

                // Versioning implementation starts here
                try
                {
                    // Get relative path from user's root folder
                    var relativeFilePath = Path.GetRelativePath(userFolderPath, targetFilePath);

                    // Generate version folder name
                    var versionFolderName = SanitizeVersionFolderName(relativeFilePath);
                    var versionFolder = Path.Combine(userFolderPath, "versions", versionFolderName);
                    Directory.CreateDirectory(versionFolder);

                    // Save initial version (1.bak)
                    var originalExtension = Path.GetExtension(targetFilePath);
                    var versionedFilePath = Path.Combine(versionFolder, $"1{originalExtension}");
                    System.IO.File.Copy(targetFilePath, versionedFilePath, true);

                    // Create empty changes zip
                    var changesZipPath = Path.Combine(versionFolder, "1-changes.zip");
                    using (var zip = ZipFile.Open(changesZipPath, ZipArchiveMode.Create)) { }

                    // Generate and save document key
                    var documentKey = GenerateDocumentKey(relativeFilePath, user.UserId, 1);
                    var keyFilePath = Path.Combine(versionFolder, "1-key.txt");
                    await System.IO.File.WriteAllTextAsync(keyFilePath, documentKey);

                    // Store in database
                    var newVersion = new Models.FileVersion
                    {
                        FilePath = relativeFilePath,
                        Version = 1,
                        Created = DateTime.UtcNow,
                        Content = await System.IO.File.ReadAllBytesAsync(targetFilePath),
                        UserId = user.UserId
                    };
                    _context.FileVersions.Add(newVersion);
                }
                catch (Exception ex)
                {
                    // Handle versioning errors without blocking upload
                    Console.WriteLine($"Versioning failed for {targetFilePath}: {ex.Message}");
                }
            }

            await _context.SaveChangesAsync();
            return Ok("Files uploaded successfully.");
        }


        #endregion

        #region Create Folder Endpoint

        [HttpPost("create-folder")]
        public async Task<IActionResult> CreateFolder([FromBody] CreateFolderRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FolderName))
            {
                return BadRequest("Folder name is required.");
            }

            var user = await GetAuthenticatedUserAsync();
            if (user == null)
            {
                return Unauthorized("User not found.");
            }

            var userFolderPath = GetUserFolderPath(user);

            var newFolderPath = string.IsNullOrEmpty(request.Path)
                ? Path.Combine(userFolderPath, request.FolderName)
                : Path.Combine(userFolderPath, request.Path, request.FolderName);

            newFolderPath = Path.GetFullPath(newFolderPath);

            if (!newFolderPath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest("Invalid folder path.");
            }

            if (Directory.Exists(newFolderPath))
            {
                return BadRequest("Folder already exists.");
            }

            try
            {
                Directory.CreateDirectory(newFolderPath);
                return Ok(new { Message = "Folder created successfully.", Path = Path.GetRelativePath(userFolderPath, newFolderPath) });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating folder: {ex.Message}");
                return StatusCode(500, "Internal server error during folder creation.");
            }
        }

        #endregion

        #region Delete Folder Endpoint

       
        [HttpPost("delete-folders")]
        public async Task<IActionResult> DeleteFolders([FromBody] DeleteFolderRequest request)
        {
            if (request?.Path == null || !request.Path.Any())
            {
                return BadRequest("At least one folder path is required.");
            }

            var user = await GetAuthenticatedUserAsync();
            if (user == null) return Unauthorized("User not found.");

            var userFolderPath = GetUserFolderPath(user);
            var results = new List<FileOperationResult>();

            foreach (var path in request.Path)
            {
                var result = new FileOperationResult { SourcePath = path };

                try
                {
                    var fullPath = Path.Combine(userFolderPath, path);
                    fullPath = Path.GetFullPath(fullPath);

                    if (!fullPath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Error = "Invalid folder path";
                        results.Add(result);
                        continue;
                    }

                    if (!Directory.Exists(fullPath))
                    {
                        result.Error = "Folder not found";
                        results.Add(result);
                        continue;
                    }

                    Directory.Delete(fullPath, recursive: true);
                    result.Success = true;
                    result.Message = "Folder deleted successfully";
                }
                catch (Exception ex)
                {
                    result.Error = ex.Message;
                }

                results.Add(result);
            }

            return Ok(new { Results = results });
        }



        #endregion



        #region Delete File Endpoint
        [HttpPost("delete-file")]
      
        public async Task<IActionResult> DeleteFile([FromBody] DeleteFileRequest request)
        {
            var user = await GetAuthenticatedUserAsync();
            if (user == null) return Unauthorized();

            var userFolderPath = GetUserFolderPath(user);
            var results = new List<FileOperationResult>();
            var trashedFiles = new List<TrashedFile>();
            var fileSharingIds = new List<int>();

            foreach (var path in request.Path)
            {
                var result = new FileOperationResult { SourcePath = path };

                try
                {
                    var fullPath = Path.Combine(userFolderPath, path);
                    fullPath = Path.GetFullPath(fullPath);

                    if (!System.IO.File.Exists(fullPath))
                    {
                        result.Error = "File not found";
                        results.Add(result);
                        continue;
                    }

                    // Revoke sharing
                    var shares = await _context.FileSharings
                        .Where(fs => fs.FilePath == path)
                        .ToListAsync();

                    fileSharingIds.AddRange(shares.Select(s => s.FileSharingId));

                    // Remove versions
                    var versions = await _context.FileVersions
                        .Where(fv => fv.FilePath == Path.GetFileName(path))
                        .ToListAsync();
                    _context.FileVersions.RemoveRange(versions);

                    // Move to trash
                    var trashedFolder = Path.Combine(userFolderPath, "trashed");
                    Directory.CreateDirectory(trashedFolder);

                    var trashedPath = Path.Combine(trashedFolder, Path.GetFileName(path));
                    System.IO.File.Move(fullPath, trashedPath, true);

                    trashedFiles.Add(new TrashedFile
                    {
                        FilePath = path,
                        DeletedAt = DateTime.UtcNow,
                        UserId = user.UserId.ToString()
                    });

                    result.Success = true;
                    result.Message = "File deleted successfully";
                }
                catch (Exception ex)
                {
                    result.Error = ex.Message;
                }

                results.Add(result);
            }

            // Batch database operations
            if (fileSharingIds.Any())
            {
                var accessControls = await _context.FileAccessControls
                    .Where(fac => fileSharingIds.Contains(fac.FileSharingId))
                    .ToListAsync();

                _context.FileAccessControls.RemoveRange(accessControls);
                _context.FileSharings.RemoveRange(
                    await _context.FileSharings
                        .Where(fs => fileSharingIds.Contains(fs.FileSharingId))
                        .ToListAsync());
            }

            if (trashedFiles.Any())
            {
                await _context.TrashedFiles.AddRangeAsync(trashedFiles);
            }

            await _context.SaveChangesAsync();

            return Ok(new { Results = results });
        }
    
       



        [HttpPost("restore-file")]
        public async Task<IActionResult> RestoreFile([FromBody] TrashedFileRequest request)
        {
            var user = await GetAuthenticatedUserAsync();
            if (user == null)
            {
                return Unauthorized();
            }

            var filePath = request.path;
            var trashedFile = await _context.TrashedFiles
                .FirstOrDefaultAsync(tf => tf.FilePath == filePath && tf.UserId == user.UserId.ToString());

            if (trashedFile == null)
            {
                return NotFound("File not found in trashed files.");
            }

            var userFolderPath = GetUserFolderPath(user);
            var trashedFolderPath = Path.Combine(userFolderPath, "trashed");
            var trashedFilePath = Path.Combine(trashedFolderPath, Path.GetFileName(filePath));
            var originalFilePath = Path.Combine(userFolderPath, filePath);

            if (!System.IO.File.Exists(trashedFilePath))
            {
                return NotFound(
                    
                    "File not found in trashed folder.");
            }

            // Ensure the original directory exists
            var originalDirectory = Path.GetDirectoryName(originalFilePath);
            if (!Directory.Exists(originalDirectory))
            {
                Directory.CreateDirectory(originalDirectory);
            }

            // Move file back to its original location
            System.IO.File.Move(trashedFilePath, originalFilePath);

            // Remove the entry from the TrashedFiles table
            _context.TrashedFiles.Remove(trashedFile);

            // Save changes to the database
            await _context.SaveChangesAsync();

            return Ok("File restored to its original location.");
        }



        #endregion

        #region  Copy/Move Endpoints

        [HttpPost("copy-files")]
        public async Task<IActionResult> CopyFiles([FromBody] FileBatchOperationRequest request)
        {
            return await HandleFileOperation(request, FileOperation.Copy);
        }

        [HttpPost("move-files")]
        public async Task<IActionResult> MoveFiles([FromBody] FileBatchOperationRequest request)
        {
            return await HandleFileOperation(request, FileOperation.Move);
        }

        private async Task<IActionResult> HandleFileOperation(FileBatchOperationRequest request, FileOperation operation)
        {
            if (request?.SourcePaths == null || !request.SourcePaths.Any())
            {
                return BadRequest("At least one source path is required.");
            }

            var user = await GetAuthenticatedUserAsync();
            if (user == null) return Unauthorized("User not found.");

            var userFolderPath = GetUserFolderPath(user);
            var results = new List<FileOperationResult>();
            var createdDirectories = new HashSet<string>();

            try
            {
                // Resolve destination directory
                var destDirectory = string.IsNullOrEmpty(request.DestinationPath)
                    ? userFolderPath
                    : Path.Combine(userFolderPath, request.DestinationPath);

                destDirectory = Path.GetFullPath(destDirectory);

                // Validate destination is within user's directory
                if (!destDirectory.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest("Invalid destination path.");
                }

                // Create destination directory if needed
                if (!Directory.Exists(destDirectory))
                {
                    Directory.CreateDirectory(destDirectory);
                    createdDirectories.Add(destDirectory);
                }

                foreach (var sourcePath in request.SourcePaths)
                {
                    var result = new FileOperationResult { SourcePath = sourcePath };

                    try
                    {
                        // Resolve full source path
                        var fullSourcePath = Path.Combine(userFolderPath, sourcePath);
                        fullSourcePath = Path.GetFullPath(fullSourcePath);

                        // Validate source path security
                        if (!fullSourcePath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
                        {
                            result.Error = "Invalid source path";
                            results.Add(result);
                            continue;
                        }

                        if (!System.IO.File.Exists(fullSourcePath))
                        {
                            result.Error = "File not found";
                            results.Add(result);
                            continue;
                        }

                        // Build destination path
                        var fileName = Path.GetFileName(fullSourcePath);
                        var destFilePath = Path.Combine(destDirectory, fileName);
                        destFilePath = Path.GetFullPath(destFilePath);

                        // Validate destination file path security
                        if (!destFilePath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
                        {
                            result.Error = "Invalid destination path";
                            results.Add(result);
                            continue;
                        }

                        // Handle existing files
                        if (System.IO.File.Exists(destFilePath))
                        {
                            if (request.OverwriteExisting)
                            {
                                System.IO.File.Delete(destFilePath);
                            }
                            else
                            {
                                result.Error = "File already exists";
                                results.Add(result);
                                continue;
                            }
                        }

                        // Perform operation
                        if (operation == FileOperation.Copy)
                        {
                            System.IO.File.Copy(fullSourcePath, destFilePath);
                            result.Message = "Copied successfully";
                        }
                        else
                        {
                            System.IO.File.Move(fullSourcePath, destFilePath);
                            result.Message = "Moved successfully";
                        }

                        result.Success = true;
                        result.NewPath = Path.GetRelativePath(userFolderPath, destFilePath);
                    }
                    catch (Exception ex)
                    {
                        result.Error = ex.Message;
                    }

                    results.Add(result);
                }

                return Ok(new
                {
                    Results = results,
                    CreatedDirectories = createdDirectories
                        .Select(d => Path.GetRelativePath(userFolderPath, d))
                });
            }
            catch (Exception ex)
            {
                // Cleanup created directories if operation failed
                foreach (var dir in createdDirectories)
                {
                    try { Directory.Delete(dir, true); } catch { }
                }

                return StatusCode(500, new
                {
                    Error = "Operation failed",
                    Details = ex.Message
                });
            }
        }
        #endregion

        #region Utility Methods

        private string GetContentType(string path)
        {
            var provider = new FileExtensionContentTypeProvider();
            if (!provider.TryGetContentType(path, out var contentType))
            {
                contentType = "application/octet-stream";
            }
            return contentType;
        }

        #endregion




        #region Archive Files Endpoint

        [HttpPost("archive-files")]
        public async Task<IActionResult> ArchiveFiles([FromBody] ArchiveFilesRequest request)
        {
            if (request == null || request.FilePaths == null || request.FilePaths.Count == 0)
            {
                return BadRequest("File paths are required.");
            }

            var user = await GetAuthenticatedUserAsync();
            if (user == null)
            {
                return Unauthorized("User not found.");
            }

            var userFolderPath = GetUserFolderPath(user);

            try
            {
                // Validate and create target directory
                var targetDirectory = string.IsNullOrEmpty(request.path)
                    ? userFolderPath
                    : Path.Combine(userFolderPath, request.path);

                targetDirectory = Path.GetFullPath(targetDirectory);
                if (!targetDirectory.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
                {
                    return BadRequest("Invalid archive path specified.");
                }

                Directory.CreateDirectory(targetDirectory);

                // Generate archive name
                var archiveName = string.IsNullOrWhiteSpace(request.ArchiveName)
                    ? $"archive-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
                    : request.ArchiveName;

                if (!archiveName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    archiveName += ".zip";
                }

                var archivePath = Path.Combine(targetDirectory, archiveName);

                using (var archiveStream = new FileStream(archivePath, FileMode.Create))
                using (var archive = new ZipArchive(archiveStream, ZipArchiveMode.Create))
                {
                    foreach (var relativePath in request.FilePaths)
                    {
                        var fullPath = Path.Combine(userFolderPath, relativePath);
                        fullPath = Path.GetFullPath(fullPath);

                        // Security validation
                        if (!fullPath.StartsWith(userFolderPath, StringComparison.OrdinalIgnoreCase))
                        {
                            return BadRequest($"Invalid path: {relativePath}");
                        }

                        if (Directory.Exists(fullPath))
                        {
                            // Add entire directory recursively
                            var directoryInfo = new DirectoryInfo(fullPath);
                            foreach (var file in directoryInfo.GetFiles("*", SearchOption.AllDirectories))
                            {
                                AddFileToArchive(archive, file, userFolderPath);
                            }
                        }
                        else if (System.IO.File.Exists(fullPath))
                        {
                            // Add single file
                            AddFileToArchive(archive, new FileInfo(fullPath), userFolderPath);
                        }
                        else
                        {
                            return NotFound($"Path not found: {relativePath}");
                        }
                    }
                }

                return Ok(new
                {
                    Message = "Files archived successfully.",
                    ArchivePath = Path.GetRelativePath(userFolderPath, archivePath),
                    Size = GetHumanReadableFileSize(new FileInfo(archivePath).Length)
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error archiving files: {ex.Message}");
                return StatusCode(500, "Internal server error during file archiving.");
            }
        }

        private void AddFileToArchive(ZipArchive archive, FileInfo file, string rootPath)
        {
            var relativePath = Path.GetRelativePath(rootPath, file.FullName);
            var entry = archive.CreateEntry(relativePath, CompressionLevel.Optimal);

            using (var entryStream = entry.Open())
            using (var fileStream = file.OpenRead())
            {
                fileStream.CopyTo(entryStream);
            }
        }


        #endregion


        #region Search Endpoint

        [HttpGet("search")]
        public async Task<IActionResult> SearchFiles([FromQuery] string query, [FromQuery] bool fuzzySearch = false,  [FromQuery] bool searchWithinFiles = false, [FromQuery] bool includeImages = false)
                {
            var user = await GetAuthenticatedUserAsync();
            var userFolderPath = GetUserFolderPath(user);
            var results = new ConcurrentBag<SearchResult>();
            var versionsDir = Path.Combine(userFolderPath, "versions");
            var trashedDir = Path.Combine(userFolderPath, "trashed");


            // 1. First search filenames using regex
            var fileMatches = Directory.GetFiles(userFolderPath, "*.*", SearchOption.AllDirectories)
        .Where(file =>
            !file.StartsWith(versionsDir, StringComparison.OrdinalIgnoreCase) &&
            !file.StartsWith(trashedDir, StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(Path.GetFileName(file), query, RegexOptions.IgnoreCase))
        .Select(file => new SearchResult
        {
            FileName = Path.GetFileName(file),
            RelativePath = Path.GetRelativePath(userFolderPath, file),
            MatchLocations = new List<string> { "filename" }
        });

            foreach (var match in fileMatches)
            {
                results.Add(match);
            }

            // 2. Search content if requested
            if (searchWithinFiles)
            {


                var contentFiles = Directory.GetFiles(userFolderPath, "*.*", SearchOption.AllDirectories)
             .Where(file =>
                 !file.StartsWith(versionsDir, StringComparison.OrdinalIgnoreCase) &&
                 !file.StartsWith(trashedDir, StringComparison.OrdinalIgnoreCase) &&
                 _allowedExtensions.Contains(Path.GetExtension(file).ToLower()));

                Parallel.ForEach(contentFiles, file =>
                {
                    try
                    {
                        var extension = Path.GetExtension(file).ToLower();
                        var content = GetFileContent(file, extension, includeImages);

                        if (string.IsNullOrEmpty(content)) return;

                        var contentResult = new SearchResult
                        {
                            FileName = Path.GetFileName(file),
                            RelativePath = Path.GetRelativePath(userFolderPath, file)
                        };

                        // Fuzzy content search
                       
                            if (fuzzySearch)
                            {
                            const int fuzzyThreshold = 65; 
                            var queryLower = query.Trim().ToLower();

                            // Improved word tokenization with special characters
                            var words = Regex.Matches(content, @"\b[\w'-]+\b")
                                            .Cast<Match>()
                                            .Select(m => m.Value.ToLower())
                                            .ToList();

                            // Use partial ratio for better substring matching
                            var matches = words
                                .Select(word => new {
                                    Word = word,
                                    Score = Fuzz.PartialRatio(queryLower, word),
                                    Exact = word.Contains(queryLower)
                                })
                                .Where(x => x.Score >= fuzzyThreshold || x.Exact)
                                .ToList();

                            if (matches.Any())
                            {
                                var bestMatch = matches.OrderByDescending(x => x.Exact)
                                                      .ThenByDescending(x => x.Score)
                                                      .First();

                                contentResult.ContentScore = bestMatch.Exact ? 100 : bestMatch.Score;
                                contentResult.ContentMatchCount = matches.Count;
                                contentResult.ContentPreview = GetFuzzyPreview(content, bestMatch.Word);
                                contentResult.MatchLocations.Add("content");
                            }
                        } 
                        // Regex content search
                        else
                        {
                            var contentLower = content.ToLower();
                            var queryLower = query.ToLower();
                            var matches = new List<int>();
                            int index = 0;

                            // Find all occurrences of the query substring
                            while ((index = contentLower.IndexOf(queryLower, index)) != -1)
                            {
                                matches.Add(index);
                                index += queryLower.Length;
                            }

                            if (matches.Count > 0)
                            {
                                contentResult.ContentScore = 100; // Exact substring match
                                contentResult.ContentMatchCount = matches.Count;
                                contentResult.ContentPreview = GetPartialMatchPreview(content, queryLower, matches);
                                contentResult.MatchLocations.Add("content");
                            }
                        }

                        if (contentResult.MatchLocations.Any())
                        {
                            results.Add(contentResult);
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"Error processing {file}: {ex.Message}");
                    }
                });
            }

            // Merge results for files that matched in both name and content
            var finalResults = results
             .GroupBy(r => r.RelativePath)
             .Select(g => new SearchResult
             {
                 FileName = g.First().FileName,
                 RelativePath = g.Key,
                 MatchLocations = g.SelectMany(r => r.MatchLocations).Distinct().ToList(),
                 ContentScore = g.Max(r => r.ContentScore),
                 ContentMatchCount = g.Sum(r => r.ContentMatchCount),
                 ContentPreview = g.FirstOrDefault(r => r.ContentPreview != null)?.ContentPreview 
             })
             .OrderByDescending(r => r.MatchLocations.Contains("filename") ? 1 : 0)
             .ThenByDescending(r => r.ContentScore)
             .ToList();

            return Ok(new
            {
                TotalFiles = finalResults.Count,
                FileNameMatches = finalResults.Count(r => r.MatchLocations.Contains("filename")),
                ContentMatches = finalResults.Count(r => r.MatchLocations.Contains("content")),
                Results = finalResults
            });
        }


        private bool IsTextFile(string extension)
        {
            var textFileExtensions = new[] { ".txt" };
            return textFileExtensions.Contains(extension);
        }

        private bool IsImageFile(string extension)
        {
            var imageFileExtensions = new[] { ".jpg", ".jpeg", ".png", ".bmp" };
            return imageFileExtensions.Contains(extension);
        }

        private bool IsPdfFile(string extension)
        {
            return extension == ".pdf";
        }

        private bool IsDocxFile(string extension)
        {
            return extension == ".docx" || extension == ".doc";
        }

        private bool IsPptxFile(string extension)
        {
            return extension == ".pptx";
        }

        private bool IsXlsxFile(string extension)
        {
            return extension == ".xlsx";
        }

        private bool RelevantMatch(string content, string query)
        {
            var regex = new Regex(query, RegexOptions.IgnoreCase);
            return regex.IsMatch(content);
        }

        private string ExtractTextFromImage(string imagePath)
        {
            string tessDataPath = Path.Combine(Directory.GetCurrentDirectory(), "tessdata");

            if (!Directory.Exists(tessDataPath))
            {
                throw new DirectoryNotFoundException($"The tessdata directory was not found at path: {tessDataPath}");
            }

            using var engine = new TesseractEngine(tessDataPath, "eng", EngineMode.Default);
            using var img = Pix.LoadFromFile(imagePath);
            using var page = engine.Process(img);
            return page.GetText();
        }

        private string ExtractTextFromPdf(string pdfPath, bool includeImages)
        {

            var text = new StringBuilder();
            var tempFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());

            try
            {
                Directory.CreateDirectory(tempFolder);
                using (var document = UglyToad.PdfPig.PdfDocument.Open(pdfPath))
                {
                    // Extract text
                    foreach (var page in document.GetPages())
                    {
                        text.AppendLine(page.Text);
                    }

                    // Extract images
                    if (includeImages)
                    {
                        var images = new List<byte[]>();
                        foreach (var page in document.GetPages())
                        {
                            foreach (var image in page.GetImages())
                            {
                                if (image is XObjectImage xObjectImage)
                                {
                                    images.Add(xObjectImage.RawBytes.ToArray());
                                }
                            }
                        }

                        // Process images
                        text.AppendLine("\n[IMAGE CONTENT]");
                        foreach (var (imgBytes, index) in images.Select((b, i) => (b, i)))
                        {
                            var tempPath = Path.Combine(tempFolder, $"img_{index}.png");
                            ProcessImage(imgBytes, tempPath);
                            text.AppendLine(ExtractTextFromImage(tempPath));
                        }
                    }
                }
            }
            finally
            {
                Directory.Delete(tempFolder, true);
            }

            return text.ToString();
        }


            private void ProcessImage(byte[] imageBytes, string outputPath)
        {
            using var image = SixLabors.ImageSharp.Image.Load(imageBytes);

            // Preprocess for better OCR
            image.Mutate(x => x
                 .Grayscale()
                 .Contrast(1.2f).GaussianSharpen(1.1f));

            image.Save(outputPath);
        }

        private string ExtractTextFromDocx(string docxPath, bool includeImages)
        {
            var text = new StringBuilder();
            using (var document = WordprocessingDocument.Open(docxPath, false))
            {
                var body = document.MainDocumentPart.Document.Body;
                text.Append(body.InnerText);

                if (includeImages)
                {
                    foreach (var imagePart in document.MainDocumentPart.ImageParts)
                    {
                        var tempImagePath = Path.GetTempFileName();
                        using (var stream = imagePart.GetStream())
                        using (var fileStream = new FileStream(tempImagePath, FileMode.Create, FileAccess.Write))
                        {
                            stream.CopyTo(fileStream);
                        }
                        text.Append(ExtractTextFromImage(tempImagePath));
                        System.IO.File.Delete(tempImagePath);
                    }
                }
            }
            return text.ToString();
        }

        private string ExtractTextFromPptx(string pptxPath, bool includeImages)
        {
            var text = new StringBuilder();
            using (var presentation = PresentationDocument.Open(pptxPath, false))
            {
                foreach (var slidePart in presentation.PresentationPart.SlideParts)
                {
                    foreach (var textElement in slidePart.Slide.Descendants<DocumentFormat.OpenXml.Drawing.Text>())
                    {
                        text.Append(textElement.Text);
                    }

                    if (includeImages)
                    {
                        foreach (var imagePart in slidePart.ImageParts)
                        {
                            var tempImagePath = Path.GetTempFileName();
                            using (var stream = imagePart.GetStream())
                            using (var fileStream = new FileStream(tempImagePath, FileMode.Create, FileAccess.Write))
                            {
                                stream.CopyTo(fileStream);
                            }
                            text.Append(ExtractTextFromImage(tempImagePath));
                            System.IO.File.Delete(tempImagePath);
                        }
                    }
                }
            }
            return text.ToString();
        }

        private string ExtractTextFromXlsx(string xlsxPath, bool includeImages)
        {
            var text = new StringBuilder();
            using (var document = SpreadsheetDocument.Open(xlsxPath, false))
            {
                foreach (var sheet in document.WorkbookPart.Workbook.Sheets)
                {
                    var worksheetPart = (WorksheetPart)document.WorkbookPart.GetPartById(((Sheet)sheet).Id);
                    foreach (var row in worksheetPart.Worksheet.Descendants<Row>())
                    {
                        foreach (var cell in row.Descendants<Cell>())
                        {
                            text.Append(cell.InnerText + " ");
                        }
                    }

                    if (includeImages && worksheetPart.DrawingsPart != null)
                    {
                        foreach (var imagePart in worksheetPart.DrawingsPart.ImageParts)
                        {
                            var tempImagePath = Path.GetTempFileName();
                            using (var stream = imagePart.GetStream())
                            using (var fileStream = new FileStream(tempImagePath, FileMode.Create, FileAccess.Write))
                            {
                                stream.CopyTo(fileStream);
                            }
                            text.Append(ExtractTextFromImage(tempImagePath));
                            System.IO.File.Delete(tempImagePath);
                        }
                    }
                }
            }
            return text.ToString();
        }
        #endregion
        #region Search Helper Methods

        private string GetFileContent(string filePath, string extension, bool includeImages)
        {
            try
            {
                // Handle different file types more robustly
                return extension.ToLower() switch
                {
                    ".txt" => System.IO.File.ReadAllText(filePath),
                    ".pdf" => ExtractTextFromPdf(filePath, includeImages) ?? string.Empty,
                    ".docx" => ExtractTextFromDocx(filePath, includeImages) ?? string.Empty,
                    ".pptx" => ExtractTextFromPptx(filePath, includeImages) ?? string.Empty,
                    ".xlsx" => ExtractTextFromXlsx(filePath, includeImages) ?? string.Empty,
                    _ when includeImages && IsImageFile(extension) => ExtractTextFromImage(filePath),
                    _ => string.Empty
                };
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error reading {filePath}: {ex.Message}");
                return string.Empty;
            }
        }



        private string GetPartialMatchPreview(string content, string queryLower, List<int> matches, int previewLength = 20)
        {
            try
            {
                var firstMatchIndex = matches.First();
                var start = Math.Max(0, firstMatchIndex - previewLength / 2);
                var end = Math.Min(content.Length, firstMatchIndex + queryLower.Length + previewLength / 2);
                var snippet = content.Substring(start, end - start);

                // Highlight all matches in the snippet
                var highlighted = new StringBuilder(snippet);
                foreach (var matchIndex in matches)
                {
                    if (matchIndex >= start && matchIndex <= end)
                    {
                        var relativeIndex = matchIndex - start;
                        highlighted.Insert(relativeIndex + queryLower.Length, "**");
                        highlighted.Insert(relativeIndex, "**");
                    }
                }

                return $"...{highlighted}...";
            }
            catch
            {
                return TruncateContent(content, previewLength);
            }
        }

            private string GetFuzzyPreview(string content, string matchedWord, int previewLength = 100)
        {
            try
            {
                
                var match = Regex.Match(content, Regex.Escape(matchedWord), RegexOptions.IgnoreCase);
                if (!match.Success) return TruncateContent(content, previewLength);

                var start = Math.Max(0, match.Index - previewLength / 2);
                var end = Math.Min(content.Length, match.Index + match.Length + previewLength / 2);
                var snippet = content.Substring(start, end - start);

                
                var highlighted = snippet.Replace(match.Value, $"**{match.Value}**");
                return $"...{highlighted}...";
            }
            catch
            {
                return TruncateContent(content, previewLength);
            }
        }


        private string TruncateContent(string content, int maxLength)
        {
            return content.Length <= maxLength
                ? content
                : content[..maxLength] + "...";
        }

        #endregion


        #region docsummerize
        [HttpGet("summarize")]
        public async Task<IActionResult> SummarizeFile([FromQuery] string fileName)
        {
            var user = await GetAuthenticatedUserAsync();
            var userFolderPath = GetUserFolderPath(user);
            var filePath = Path.Combine(userFolderPath, fileName);

            if (!System.IO.File.Exists(filePath))
            {
                return NotFound("File not found.");
            }

            string fileContent;
            var extension = Path.GetExtension(filePath).ToLower();

            if (IsTextFile(extension))
            {
                fileContent = await System.IO.File.ReadAllTextAsync(filePath);
            }
            else if (IsImageFile(extension))
            {
                fileContent = ExtractTextFromImage(filePath);
            }
            else if (IsPdfFile(extension))
            {
                fileContent = ExtractTextFromPdf(filePath, true);
            }
            else if (IsDocxFile(extension))
            {
                fileContent = ExtractTextFromDocx(filePath, false);
            }
            else if (IsPptxFile(extension))
            {
                fileContent = ExtractTextFromPptx(filePath, false);
            }
            else if (IsXlsxFile(extension))
            {
                fileContent = ExtractTextFromXlsx(filePath, false);
            }
            else
            {
                return BadRequest("Unsupported file type.");
            }

            var summary = await GetGeminiSummary(fileContent);
            return Ok(summary);
        }
        private async Task<string> GetGeminiSummary(string text)
        {
            var apiKey = _configuration["GeminiApi:Key"];
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/gemini-2.0-flash:generateContent?key={apiKey}";

           
            var prompt = $@"Analyze the following document and provide a structured summary :
                    Summary:
                    - Concise key points in bullet form or pargragh with heading 
                    - Focus on main ideas and important details
                    - Use clear, professional language
                    Conclusion:
                    - Final observations or recommendations
                    - Overall significance of the content

                    Avoid these phrases:
                    - 'This document discusses...'
                    - 'The text talks about...'
                    - 'In this file...'
                    - Any conversational language

                    Document Content:
{text}";

            using (var httpClient = new HttpClient())
            {
                var requestBody = new
                {
                    contents = new[]
                    {
                new
                {
                    parts = new[]
                    {
                        new { text = prompt }
                    }
                }
            },
                    generationConfig = new
                    {
                        temperature = 0.3,
                        topP = 0.8,
                        maxOutputTokens = 512
                    }
                };

                var content = new StringContent(JsonConvert.SerializeObject(requestBody),
                              Encoding.UTF8,
                              "application/json");

                var response = await httpClient.PostAsync(url, content);

                if (!response.IsSuccessStatusCode)
                {
                    throw new Exception($"Gemini API error: {response.StatusCode}");
                }

                var responseContent = await response.Content.ReadAsStringAsync();
                var result = JsonConvert.DeserializeObject<dynamic>(responseContent);

                return result?.candidates?[0]?.content?.parts?[0]?.text?.ToString()?.Trim()
                       ?? "Summary unavailable";
            }
        }
        [HttpGet("summarize-shared-file")]
        public async Task<IActionResult> SummarizeSharedFile([FromQuery] int fileSharingId)
        {
            try
            {
                // Authenticate the current user
                var currentUser = await GetAuthenticatedUserAsync();
                if (currentUser == null)
                {
                    return Unauthorized("User not authenticated.");
                }

                // Retrieve the file sharing record with necessary includes
                var fileSharing = await _context.FileSharings
                    .Include(fs => fs.OwnerUser)
                        .ThenInclude(u => u.Company)
                    .Include(fs => fs.FileAccessControls)
                        .ThenInclude(fac => fac.AccessType)
                    .FirstOrDefaultAsync(fs => fs.FileSharingId == fileSharingId && fs.SharedWithUserId == currentUser.UserId);

                if (fileSharing == null)
                {
                    return StatusCode(403, "File not shared with you or does not exist.");
                }

                // Check access controls
                var accessControl = fileSharing.FileAccessControls.FirstOrDefault();
                if (accessControl == null)
                {
                    return StatusCode(403, "No access control found.");
                }

                // Validate time restrictions if applicable
                var now = DateTime.UtcNow;
                if (accessControl.AccessType.RequiresTimeRestriction == true)
                {
                    if (accessControl.StartTime > now || (accessControl.EndTime.HasValue && accessControl.EndTime < now))
                    {
                        return StatusCode(403, "Access time has expired.");
                    }
                }

                // Get the owner's directory path
                var owner = fileSharing.OwnerUser;
                var ownerFolderPath = GetUserFolderPath(owner);
                var fullPath = Path.Combine(ownerFolderPath, fileSharing.FilePath);

                // Ensure the file exists and is not a directory
                if (Directory.Exists(fullPath))
                {
                    return BadRequest("Cannot summarize a directory.");
                }
                if (!System.IO.File.Exists(fullPath))
                {
                    return NotFound("File not found.");
                }

                // Extract content based on file type
                var extension = Path.GetExtension(fullPath).ToLower();
                string content;
                try
                {
                    content = extension switch
                    {
                        ".txt" => await System.IO.File.ReadAllTextAsync(fullPath),
                        ".pdf" => ExtractTextFromPdf(fullPath, includeImages: false),
                        ".docx" => ExtractTextFromDocx(fullPath, includeImages: false),
                        ".pptx" => ExtractTextFromPptx(fullPath, includeImages: false),
                        ".xlsx" => ExtractTextFromXlsx(fullPath, includeImages: false),
                        _ when IsImageFile(extension) => ExtractTextFromImage(fullPath),
                        _ => throw new NotSupportedException("Unsupported file type.")
                    };
                }
                catch (Exception ex)
                {
                    return StatusCode(500, $"Error extracting file content: {ex.Message}");
                }

                // Generate summary using Gemini API
                var summary = await GetGeminiSummary(content);
                return Ok(new { Summary = summary });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating shared file summary: {ex.Message}");
                return StatusCode(500, "An error occurred while generating the summary.");
            }
        }
        #endregion


        #region Logging Methods
        private async Task LogFileAccess(int fileVersionId, int userId, string accessType)
        {
            try
            {
                var logEntry = new FileAccessLog
                {
                    FileVersionId = fileVersionId,
                    UserId = userId,
                    AccessType = accessType,
                    AccessTime = DateTime.UtcNow
                };

                _context.FileAccessLogs.Add(logEntry);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error logging file access: {ex.Message}");
            }
        }

        private async Task LogFileShare(int fileVersionId, int ownerId, int sharedWithId)
        {
            try
            {
                var logEntry = new FileShareLog
                {
                    FileVersionId = fileVersionId,
                    OwnerUserId = ownerId,
                    SharedWithUserId = sharedWithId,
                    ShareTime = DateTime.UtcNow
                };

                _context.FileShareLogs.Add(logEntry);
                await _context.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error logging file share: {ex.Message}");
            }
        }
        #endregion



        #region Enhanced File Sharing Endpoints

        [HttpPost("share-file")]
        public async Task<IActionResult> ShareFile([FromBody] ShareFileRequest request)
        {
            if (request == null || request.FilePaths == null || !request.FilePaths.Any()
                || request.SharedWithUsers == null || !request.SharedWithUsers.Any())
            {
                return BadRequest("Invalid sharing request parameters.");
            }

            var currentUser = await GetAuthenticatedUserAsync();
            if (currentUser == null) return Unauthorized("User not authenticated.");

            var userFolderPath = GetUserFolderPath(currentUser);
            var accessType = await _context.AccessTypes.FindAsync(request.AccessTypeId);
            if (accessType == null) return BadRequest("Invalid access type.");

            var newSharings = new List<FileSharing>();
            var newAccessControls = new List<FileAccessControl>();
            var errors = new List<string>();

            foreach (var filePath in request.FilePaths)
            {
                var fullFilePath = Path.Combine(userFolderPath, filePath);
                if (!System.IO.File.Exists(fullFilePath))
                {
                    errors.Add($"File not found: {filePath}");
                    continue;
                }
                var fileVersion = await _context.FileVersions
           .Where(v => v.FilePath == filePath && v.UserId == currentUser.UserId)
           .OrderByDescending(v => v.Version)
           .FirstOrDefaultAsync();

                if (fileVersion != null)
                {
                    foreach (var sharedWithUserId in request.SharedWithUsers)
                    {
                        await LogFileShare(fileVersion.Id, currentUser.UserId, sharedWithUserId);
                        var sharedWithUser = await _context.Users
                            .Include(u => u.Company)
                            .FirstOrDefaultAsync(u => u.UserId == sharedWithUserId);

                        if (sharedWithUser == null)
                        {
                            errors.Add($"User {sharedWithUserId} not found");
                            continue;
                        }

                        if (currentUser.Company.CompanyId != sharedWithUser.Company.CompanyId)
                        {
                            errors.Add($"Cannot share with user {sharedWithUserId} (different company)");
                            continue;
                        }

                        if (await _context.FileSharings.AnyAsync(fs =>
                            fs.FilePath == filePath &&
                            fs.OwnerUserId == currentUser.UserId &&
                            fs.SharedWithUserId == sharedWithUserId))
                        {
                            errors.Add($"Already shared with user {sharedWithUserId}");
                            continue;
                        }

                        var fileSharing = new FileSharing
                        {
                            FilePath = filePath,
                            OwnerUserId = currentUser.UserId,
                            SharedWithUserId = sharedWithUserId,
                            CreatedAt = DateTime.UtcNow,
                            ExpirationTime = (accessType.RequiresTimeRestriction ?? false) ? request.ExpirationTime : null

                        };

                        newSharings.Add(fileSharing);
                    }
                }
            }

            await _context.FileSharings.AddRangeAsync(newSharings);
            await _context.SaveChangesAsync(); // Generate IDs for FileAccessControl

            foreach (var sharing in newSharings)
            {
                newAccessControls.Add(new FileAccessControl
                {
                    FileSharingId = sharing.FileSharingId,
                    AccessTypeId = request.AccessTypeId,
                    IsAllowed = true,
                    StartTime = DateTime.UtcNow,
                    EndTime = sharing.ExpirationTime
                });
            }

            await _context.FileAccessControls.AddRangeAsync(newAccessControls);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                Message = $"Shared {newSharings.Count} file(s)",
                Errors = errors,
                SuccessCount = newSharings.Count
            });
        }
        [HttpGet("sent-shared-files")]
        public async Task<IActionResult> GetSentSharedFiles()
        {
            var currentUser = await GetAuthenticatedUserAsync();
            if (currentUser == null) return Unauthorized("User not authenticated.");

            var sharedFiles = await _context.FileSharings
                .Where(fs => fs.OwnerUserId == currentUser.UserId)
                .Include(fs => fs.SharedWithUser)
                .Include(fs => fs.FileAccessControls)
                .ThenInclude(fac => fac.AccessType)
                .ToListAsync();

            var userFolderPath = GetUserFolderPath(currentUser);

            var result = sharedFiles.Select(fs =>
            {
                var fullPath = Path.Combine(userFolderPath, fs.FilePath);
                var isDirectory = Directory.Exists(fullPath);
                var exists = isDirectory || System.IO.File.Exists(fullPath);

                DateTime? lastModified = null;
                string size = "—";
                string type = "Unknown";

                if (exists)
                {
                    if (isDirectory)
                    {
                        type = "Folder";
                        lastModified = Directory.GetLastWriteTime(fullPath);
                    }
                    else
                    {
                        type = "File";
                        var fileInfo = new FileInfo(fullPath);
                        lastModified = fileInfo.LastWriteTime;
                        size = GetHumanReadableFileSize(fileInfo.Length);
                    }
                }

                return new
                {
                    FilePath = fs.FilePath,
                    FileName = Path.GetFileName(fs.FilePath),
                    Type = type,
                    Size = size,
                    SendToUserId = fs.SharedWithUserId,
                    LastModified = lastModified.HasValue ?
                        GetFormattedLastModified(lastModified.Value) : "N/A",
                    AccessType = fs.FileAccessControls.FirstOrDefault()?.AccessType.AccessName,
                    Expire = fs.ExpirationTime?.ToString("dd-MM-yyyy HH:mm"),
                    SharedWith = fs.SharedWithUser.Username
                };
            });

            return Ok(result);
        }

        [HttpGet("trashed-files")]
        public async Task<IActionResult> GetTrashedFiles()
        {
            try
            {
                var user = await GetAuthenticatedUserAsync();
                if (user == null)
                {
                    return Unauthorized("User not authenticated.");
                }

                // Query trashed files for the current user
                var trashedFiles = await _context.TrashedFiles
                    .Where(tf => tf.UserId == user.UserId.ToString())
                    .ToListAsync();

                var userFolderPath = GetUserFolderPath(user);
                var trashFolder = Path.Combine(userFolderPath, "trashed");

                var response = trashedFiles.Select(tf =>
                {
                    var fileName = Path.GetFileName(tf.FilePath);
                    var trashedFilePath = Path.Combine(trashFolder, fileName);
                    var exists = System.IO.File.Exists(trashedFilePath);

                    return new
                    {
                        TrashedFileId = tf.Id,
                        OriginalPath = tf.FilePath,
                        FileName = fileName,
                        DeletedAt = tf.DeletedAt.ToString("dd-MM-yyyy HH:mm"),
                        FileExists = exists
                    };
                });

                return Ok(response);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error retrieving trashed files: {ex.Message}");
                return StatusCode(500, "Internal server error while retrieving trashed files.");
            }
        }

        [HttpGet("received-shared-files")]
        public async Task<IActionResult> GetReceivedSharedFiles()
        {
            var currentUser = await GetAuthenticatedUserAsync();
            if (currentUser == null) return Unauthorized("User not authenticated.");

            var receivedFiles = await _context.FileSharings
                .Where(fs => fs.SharedWithUserId == currentUser.UserId)
                .Include(fs => fs.OwnerUser)
                    .ThenInclude(u => u.Company)
                .Include(fs => fs.FileAccessControls)
                .ThenInclude(fac => fac.AccessType)
                .ToListAsync();

            var result = receivedFiles.Select(fs =>
            {
                var owner = fs.OwnerUser;
                var ownerFolderPath = Path.Combine(
                    Directory.GetCurrentDirectory(),
                    "wwwroot",
                    owner.Company.CompanyName,
                    owner.Email
                );
                var fullPath = Path.Combine(ownerFolderPath, fs.FilePath);
                var isDirectory = Directory.Exists(fullPath);
                var exists = isDirectory || System.IO.File.Exists(fullPath);

                DateTime? lastModified = null;
                string size = "—";
                string type = "Unknown";

                if (exists)
                {
                    if (isDirectory)
                    {
                        type = "Folder";
                        lastModified = Directory.GetLastWriteTime(fullPath);
                    }
                    else
                    {
                        type = "File";
                        var fileInfo = new FileInfo(fullPath);
                        lastModified = fileInfo.LastWriteTime;
                        size = GetHumanReadableFileSize(fileInfo.Length);
                    }
                }

                return new
                {
                    OwnerUsername = fs.OwnerUser.Username,
                    FilePath = fs.FilePath,
                    FileName = Path.GetFileName(fs.FilePath),
                    FileSharingId = fs.FileSharingId,
                    Type = type,
                    Size = size,
                    LastModified = lastModified.HasValue ?
                        GetFormattedLastModified(lastModified.Value) : "N/A",
                    AccessType = fs.FileAccessControls.FirstOrDefault()?.AccessType.AccessName,
                    Created = fs.CreatedAt.ToString(),
                    Expiry = fs.ExpirationTime?.ToString("dd-MM-yyyy HH:mm")
                };
            });

            return Ok(result);
        }

        [HttpGet("can-access-file")]
        public async Task<IActionResult> CanAccessFile([FromQuery] string filePath)
        {
            var currentUser = await GetAuthenticatedUserAsync();
            if (currentUser == null)
            {
                return Unauthorized("User not authenticated.");
            }

            var now = DateTime.UtcNow;

            var fileAccess = await _context.FileSharings
                .Where(fs =>
                    fs.SharedWithUserId == currentUser.UserId &&
                    fs.FilePath == filePath)
                .Include(fs => fs.FileAccessControls)
                .ThenInclude(fac => fac.AccessType)
                .FirstOrDefaultAsync();

            if (fileAccess == null)
            {
                return Forbid("File not shared with you.");
            }

            var accessControl = fileAccess.FileAccessControls.FirstOrDefault();
            if (accessControl == null)
            {
                return Forbid("No access control found.");
            }

            // Check time restrictions if applicable
            if (accessControl.AccessType.RequiresTimeRestriction == true)
            {
                if (accessControl.StartTime > now ||
                    (accessControl.EndTime.HasValue && accessControl.EndTime < now))
                {
                    return Forbid("Access time has expired.");
                }
            }

            // Detailed access type handling
            var accessDetails = GetAccessTypeDetails(accessControl.AccessType.AccessName);

            return Ok(new
            {
                CanAccess = true,
                AccessType = accessControl.AccessType.AccessName,
                Permissions = accessDetails
            });
        }

        [HttpDelete("revoke-sharing")]
        public async Task<IActionResult> RevokeFileSharing([FromBody] RevokeShareRequest request)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.FilePath) || request.SharedWithUserId <= 0)
            {
                return BadRequest("Invalid revoke request parameters.");
            }

            var currentUser = await GetAuthenticatedUserAsync();
            if (currentUser == null)
            {
                return Unauthorized("User not authenticated.");
            }

            var fileSharing = await _context.FileSharings
                .FirstOrDefaultAsync(fs =>
                    fs.FilePath == request.FilePath &&
                    fs.OwnerUserId == currentUser.UserId &&
                    fs.SharedWithUserId == request.SharedWithUserId);

            if (fileSharing == null)
            {
                return NotFound("Sharing record not found.");
            }

            // Remove associated access controls
            var accessControls = await _context.FileAccessControls
            .Where(fac => fac.FileSharingId == fileSharing.FileSharingId)
                .ToListAsync();

            _context.FileAccessControls.RemoveRange(accessControls);
            _context.FileSharings.Remove(fileSharing);

            await _context.SaveChangesAsync();

            return Ok(new { Message = "File sharing revoked successfully." });
        }

        // Utility method to get access type details
        private Dictionary<string, bool> GetAccessTypeDetails(string accessType)
        {
            return accessType switch
            {
                "NormalView" => new Dictionary<string, bool>
                {
                    ["download"] = true,
                    ["print"] = true,
                    ["edit"] = false
                },
                "StrictView" => new Dictionary<string, bool>
                {
                    ["download"] = false,
                    ["print"] = false,
                    ["edit"] = false,
                    ["copy"] = false
                },
                "Editor" => new Dictionary<string, bool>
                {
                    ["download"] = true,
                    ["print"] = true,
                    ["edit"] = true
                },
                "ViewOnce" => new Dictionary<string, bool>
                {
                    ["download"] = false,
                    ["print"] = false,
                    ["edit"] = false,
                    ["viewOnce"] = true
                },
                "NormalViewTimeShared" => new Dictionary<string, bool>
                {
                    ["download"] = true,
                    ["print"] = true,
                    ["edit"] = false,
                   
                    ["timeRestricted"] = true
                },
                "StrictViewTimeShared" => new Dictionary<string, bool>
                {
                    ["download"] = false,
                    ["print"] = false,
                    ["edit"] = false,
                     ["copy"] = false,
                    ["timeRestricted"] = true
                },
                _ => new Dictionary<string, bool>()
            };
        }

        private string SanitizeForFolderName(string fileName)
        {
           
            var lastDotIndex = fileName.LastIndexOf('.');
            return lastDotIndex > 0
                ? $"{fileName[..lastDotIndex]}_{fileName[(lastDotIndex + 1)..]}"
                : fileName;
        }

        // Request models
        public class ShareFileRequest
        {
            public List<string> FilePaths { get; set; }
            public List<int> SharedWithUsers { get; set; }
            public int AccessTypeId { get; set; }
            public DateTime? ExpirationTime { get; set; }
        }

        public class RevokeShareRequest
        {
            public string FilePath { get; set; }
            public int SharedWithUserId { get; set; }
        }
    }



}
#endregion
