namespace IskoFind.Services;

/// <summary>
/// Centralizes image upload validation (extension, MIME type, magic bytes, size limit)
/// and safe storage/deletion for public item photos and private student ID proof images.
/// </summary>
public static class FileUploadHelper
{
    public const long MaxUploadBytes = 5 * 1024 * 1024; // 5 MB
    public const string PrivateClaimPrefix = "private:claims/";

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    private static readonly HashSet<string> AllowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/jpg", "image/pjpeg", "image/png", "image/webp", "image/gif"
    };

    public static async Task<(bool IsValid, string? ErrorMessage, string NormalizedExtension)> ValidateImageAsync(IFormFile? file)
    {
        if (file == null || file.Length == 0)
        {
            return (false, "No image file was provided.", string.Empty);
        }

        if (file.Length > MaxUploadBytes)
        {
            return (false, "Uploaded image must not exceed 5 MB.", string.Empty);
        }

        var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
        {
            return (false, "Only JPG, PNG, WEBP, or GIF image files are allowed.", string.Empty);
        }

        if (!string.IsNullOrWhiteSpace(file.ContentType) && !AllowedMimeTypes.Contains(file.ContentType.Trim()))
        {
            return (false, "Invalid image MIME type. Only JPG, PNG, WEBP, or GIF images are allowed.", string.Empty);
        }

        var header = new byte[12];
        int bytesRead;
        await using (var stream = file.OpenReadStream())
        {
            bytesRead = await stream.ReadAsync(header.AsMemory(0, header.Length));
        }

        if (!MatchesMagicBytes(ext, header, bytesRead))
        {
            return (false, "The uploaded file content does not match a valid JPG, PNG, WEBP, or GIF image.", string.Empty);
        }

        return (true, null, ext);
    }

    private static bool MatchesMagicBytes(string ext, byte[] header, int bytesRead)
    {
        if (bytesRead < 3) return false;

        return ext switch
        {
            ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => bytesRead >= 8 &&
                      header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
                      header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A,
            ".gif" => bytesRead >= 6 &&
                      header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38 &&
                      (header[4] == 0x37 || header[4] == 0x39) && header[5] == 0x61,
            ".webp" => bytesRead >= 12 &&
                       header[0] == 0x52 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x46 &&
                       header[8] == 0x57 && header[9] == 0x45 && header[10] == 0x42 && header[11] == 0x50,
            _ => false
        };
    }

    public static async Task<string> SavePublicItemImageAsync(IWebHostEnvironment environment, IFormFile file, string normalizedExtension)
    {
        var webRoot = GetWebRoot(environment);
        var uploadDir = Path.Combine(webRoot, "uploads", "items");
        Directory.CreateDirectory(uploadDir);

        var fileName = $"{Guid.NewGuid():N}{normalizedExtension}";
        var fullPath = Path.Combine(uploadDir, fileName);

        await using var stream = new FileStream(fullPath, FileMode.CreateNew);
        await file.CopyToAsync(stream);

        return $"/uploads/items/{fileName}";
    }

    public static async Task<string> SavePrivateClaimProofAsync(IWebHostEnvironment environment, IFormFile file, string normalizedExtension)
    {
        var privateDir = GetPrivateClaimsRoot(environment);
        Directory.CreateDirectory(privateDir);

        var fileName = $"{Guid.NewGuid():N}{normalizedExtension}";
        var fullPath = Path.Combine(privateDir, fileName);

        await using var stream = new FileStream(fullPath, FileMode.CreateNew);
        await file.CopyToAsync(stream);

        return $"{PrivateClaimPrefix}{fileName}";
    }

    public static (string? FullPath, string ContentType) ResolveClaimProofFile(IWebHostEnvironment environment, string? storedPath)
    {
        if (string.IsNullOrWhiteSpace(storedPath))
        {
            return (null, "application/octet-stream");
        }

        string? fullPath = null;

        if (storedPath.StartsWith(PrivateClaimPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var fileName = Path.GetFileName(storedPath[PrivateClaimPrefix.Length..]);
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                var privateRoot = Path.GetFullPath(GetPrivateClaimsRoot(environment)) + Path.DirectorySeparatorChar;
                var candidate = Path.GetFullPath(Path.Combine(privateRoot, fileName));
                if (candidate.StartsWith(privateRoot, StringComparison.OrdinalIgnoreCase))
                {
                    fullPath = candidate;
                }
            }
        }
        else if (storedPath.StartsWith("/uploads/claims/", StringComparison.OrdinalIgnoreCase))
        {
            // Support legacy claim proof images that were previously stored under wwwroot/uploads/claims.
            var fileName = Path.GetFileName(storedPath["/uploads/claims/".Length..]);
            if (!string.IsNullOrWhiteSpace(fileName))
            {
                var legacyRoot = Path.GetFullPath(Path.Combine(GetWebRoot(environment), "uploads", "claims")) + Path.DirectorySeparatorChar;
                var candidate = Path.GetFullPath(Path.Combine(legacyRoot, fileName));
                if (candidate.StartsWith(legacyRoot, StringComparison.OrdinalIgnoreCase))
                {
                    fullPath = candidate;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(fullPath) || !File.Exists(fullPath))
        {
            return (null, "application/octet-stream");
        }

        var ext = Path.GetExtension(fullPath).ToLowerInvariant();
        var contentType = ext switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "application/octet-stream"
        };

        return (fullPath, contentType);
    }

    public static void DeleteStoredFile(IWebHostEnvironment environment, string? storedPath)
    {
        if (string.IsNullOrWhiteSpace(storedPath))
        {
            return;
        }

        if (storedPath.StartsWith(PrivateClaimPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var (fullPath, _) = ResolveClaimProofFile(environment, storedPath);
            if (!string.IsNullOrWhiteSpace(fullPath) && File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }
            return;
        }

        if (!storedPath.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var webRoot = GetWebRoot(environment);
        var uploadsRoot = Path.GetFullPath(Path.Combine(webRoot, "uploads")) + Path.DirectorySeparatorChar;
        var diskPath = Path.GetFullPath(Path.Combine(
            webRoot,
            storedPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));

        if (diskPath.StartsWith(uploadsRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(diskPath))
        {
            File.Delete(diskPath);
        }
    }

    private static string GetWebRoot(IWebHostEnvironment environment)
    {
        return string.IsNullOrWhiteSpace(environment.WebRootPath)
            ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
            : environment.WebRootPath;
    }

    private static string GetPrivateClaimsRoot(IWebHostEnvironment environment)
    {
        var contentRoot = string.IsNullOrWhiteSpace(environment.ContentRootPath)
            ? Directory.GetCurrentDirectory()
            : environment.ContentRootPath;

        return Path.Combine(contentRoot, "App_Data", "private-uploads", "claims");
    }
}
