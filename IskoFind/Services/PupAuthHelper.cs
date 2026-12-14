using System.Globalization;
using System.Security.Claims;
using IskoFind.Models;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace IskoFind.Services
{
    /// <summary>
    /// Shared claim-extraction, PUP domain validation, Azure AD configuration guard,
    /// and session/cookie principal helpers for the no-database IskoFind/Hanapp prototype.
    /// </summary>
    public static class PupAuthHelper
    {
        public const string SessionKeyUserId = "IskoFind_UserId";
        public const string PupStudentDomain = "@iskolarngbayan.pup.edu.ph";
        public const string PlaceholderClientId = "00000000-0000-0000-0000-000000000000";

        private static readonly string[] EmailClaimTypes =
        {
            "preferred_username",
            "upn",
            "email",
            ClaimTypes.Email,
            "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress",
            ClaimTypes.Upn,
            "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/upn",
            "unique_name"
        };

        public static bool IsAzureAdConfigured(IConfiguration configuration)
        {
            var clientId = configuration["AzureAd:ClientId"]?.Trim();
            return !string.IsNullOrWhiteSpace(clientId)
                   && !clientId.Equals(PlaceholderClientId, StringComparison.OrdinalIgnoreCase)
                   && !clientId.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);
        }

        public static string? ExtractEmail(ClaimsPrincipal? principal)
        {
            if (principal == null) return null;

            foreach (var claimType in EmailClaimTypes)
            {
                var value = principal.FindFirst(claimType)?.Value?.Trim();
                if (!string.IsNullOrWhiteSpace(value) && value.Contains('@'))
                {
                    return value;
                }
            }

            var nameValue = principal.FindFirst(ClaimTypes.Name)?.Value?.Trim();
            if (!string.IsNullOrWhiteSpace(nameValue) && nameValue.Contains('@'))
            {
                return nameValue;
            }

            return null;
        }

        public static string ExtractDisplayName(ClaimsPrincipal? principal, string email)
        {
            var rawName = principal?.FindFirst("name")?.Value?.Trim()
                          ?? principal?.FindFirst(ClaimTypes.Name)?.Value?.Trim()
                          ?? principal?.FindFirst("given_name")?.Value?.Trim();

            if (!string.IsNullOrWhiteSpace(rawName) && !rawName.Contains('@'))
            {
                return rawName;
            }

            var localPart = email.Split('@')[0].Replace('.', ' ').Replace('_', ' ').Replace('-', ' ');
            return string.IsNullOrWhiteSpace(localPart)
                ? "PUP Iskolar"
                : CultureInfo.CurrentCulture.TextInfo.ToTitleCase(localPart.ToLowerInvariant());
        }

        public static bool IsValidPupStudentEmail(string? email)
        {
            if (string.IsNullOrWhiteSpace(email)) return false;
            var trimmed = email.Trim();
            var atIndex = trimmed.IndexOf('@');
            return atIndex > 0
                   && atIndex == trimmed.LastIndexOf('@')
                   && !trimmed.Contains(' ')
                   && trimmed.EndsWith(PupStudentDomain, StringComparison.OrdinalIgnoreCase);
        }

        public static StudentUser FindOrCreateInMemoryUser(string email, string? displayName = null)
        {
            var normalizedEmail = email.Trim();
            var existing = IskoFindStore.Users.FirstOrDefault(u =>
                u.Email.Equals(normalizedEmail, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                if (!string.IsNullOrWhiteSpace(displayName) && string.IsNullOrWhiteSpace(existing.FullName))
                {
                    existing.FullName = displayName.Trim();
                }
                return existing;
            }

            var resolvedName = string.IsNullOrWhiteSpace(displayName)
                ? ExtractDisplayName(null, normalizedEmail)
                : displayName.Trim();

            var created = new StudentUser
            {
                Id = "u_" + Guid.NewGuid().ToString("N")[..8],
                FullName = resolvedName,
                StudentNumber = $"2024-{Random.Shared.Next(10000, 99999)}-MN-0",
                Email = normalizedEmail,
                Password = string.Empty,
                Campus = "PUP Sta. Mesa (Main Campus)",
                College = "College of Computer and Information Sciences (CCIS)",
                ProgramYear = "BS Information Technology",
                Role = "student",
                Verified = true,
                Avatar = $"https://api.dicebear.com/7.x/avataaars/svg?seed={Uri.EscapeDataString(resolvedName)}"
            };

            IskoFindStore.Users.Add(created);
            return created;
        }

        public static ClaimsPrincipal BuildCookiePrincipal(StudentUser user)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id),
                new(ClaimTypes.Name, user.FullName),
                new(ClaimTypes.Email, user.Email),
                new("preferred_username", user.Email),
                new(ClaimTypes.Role, user.Role)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            return new ClaimsPrincipal(identity);
        }

        public static StudentUser? ResolveCurrentUser(HttpContext httpContext, ClaimsPrincipal? principal)
        {
            var uid = httpContext.Session.GetString(SessionKeyUserId);
            if (!string.IsNullOrEmpty(uid))
            {
                var sessionUser = IskoFindStore.Users.FirstOrDefault(u => u.Id == uid);
                if (sessionUser != null)
                {
                    return sessionUser;
                }
            }

            if (principal?.Identity?.IsAuthenticated == true)
            {
                var claimEmail = ExtractEmail(principal);
                if (!string.IsNullOrWhiteSpace(claimEmail))
                {
                    var existing = IskoFindStore.Users.FirstOrDefault(u =>
                        u.Email.Equals(claimEmail, StringComparison.OrdinalIgnoreCase));

                    if (existing != null)
                    {
                        httpContext.Session.SetString(SessionKeyUserId, existing.Id);
                        return existing;
                    }

                    if (IsValidPupStudentEmail(claimEmail))
                    {
                        var displayName = ExtractDisplayName(principal, claimEmail);
                        var provisioned = FindOrCreateInMemoryUser(claimEmail, displayName);
                        httpContext.Session.SetString(SessionKeyUserId, provisioned.Id);
                        return provisioned;
                    }
                }
            }

            return null;
        }
    }
}
