using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;

namespace IskoFind.Services;

/// <summary>
/// Centralizes image upload validation (extension, MIME type, magic bytes, dimensions, pixel limits,
/// real decoding, and metadata-stripped re-encoding) and safe storage/deletion for public item photos
/// and private student ID proof images.
/// </summary>
public static class FileUploadHelper
{
    public const long MaxUploadBytes = 5 * 1024 * 1024; // 5 MB
    public const int MaxImageDimension = 4096;
    public const long MaxImagePixels = 16_000_000; // 16 MP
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
        await using (var headerStream = file.OpenReadStream())
        {
            bytesRead = await headerStream.ReadAsync(header.AsMemory(0, header.Length));
        }

        if (!MatchesMagicBytes(ext, header, bytesRead))
        {
            return (false, "The uploaded file content does not match a valid JPG, PNG, WEBP, or GIF image.", string.Empty);
        }

        try
        {
            await using var identifyStream = file.OpenReadStream();
            var info = await Image.IdentifyAsync(identifyStream);
            if (info == null || info.Width <= 0 || info.Height <= 0)
            {
                return (false, "The uploaded image dimensions could not be verified.", string.Empty);
            }

            if (info.Width > MaxImageDimension || info.Height > MaxImageDimension)
            {
                return (false, $"Image dimensions must not exceed {MaxImageDimension}x{MaxImageDimension} pixels.", string.Empty);
            }

            if ((long)info.Width * info.Height > MaxImagePixels)
            {
                return (false, $"Image resolution must not exceed {MaxImagePixels / 1_000_000} megapixels.", string.Empty);
            }

            await using var decodeStream = file.OpenReadStream();
            using var decoded = await Image.LoadAsync(decodeStream);
        }
        catch (Exception)
        {
            return (false, "The uploaded file could not be decoded as a valid image.", string.Empty);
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

        await ReencodeAndSaveAsync(file, fullPath, normalizedExtension);

        return $"/uploads/items/{fileName}";
    }

    public static async Task<string> SavePrivateClaimProofAsync(IWebHostEnvironment environment, IFormFile file, string normalizedExtension)
    {
        var privateDir = GetPrivateClaimsRoot(environment);
        Directory.CreateDirectory(privateDir);

        var fileName = $"{Guid.NewGuid():N}{normalizedExtension}";
        var fullPath = Path.Combine(privateDir, fileName);

        await ReencodeAndSaveAsync(file, fullPath, normalizedExtension);

        return $"{PrivateClaimPrefix}{fileName}";
    }

    private static async Task ReencodeAndSaveAsync(IFormFile file, string destinationPath, string normalizedExtension)
    {
        await using var input = file.OpenReadStream();
        using var image = await Image.LoadAsync(input);

        // Strip metadata (EXIF/IPTC/XMP) and re-encode to a clean image file.
        image.Metadata.ExifProfile = null;
        image.Metadata.IptcProfile = null;
        image.Metadata.XmpProfile = null;

        await using var output = new FileStream(destinationPath, FileMode.CreateNew);
        switch (normalizedExtension.ToLowerInvariant())
        {
            case ".jpg":
            case ".jpeg":
                await image.SaveAsJpegAsync(output, new JpegEncoder { Quality = 90 });
                break;
            case ".png":
                await image.SaveAsPngAsync(output, new PngEncoder());
                break;
            case ".webp":
                await image.SaveAsWebpAsync(output, new WebpEncoder { Quality = 90 });
                break;
            case ".gif":
                await image.SaveAsGifAsync(output, new GifEncoder());
                break;
            default:
                throw new InvalidOperationException($"Unsupported image extension '{normalizedExtension}'.");
        }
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
