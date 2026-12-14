using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;
using IskoFind.Services;

namespace IskoFind.Controllers
{
    public class AccountController : Controller
    {
        private readonly ILogger<AccountController> _logger;

        public AccountController(ILogger<AccountController> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Directly initiates the live Microsoft Entra ID (Azure AD) OpenID Connect sign-in redirect.
        /// </summary>
        [HttpGet]
        public IActionResult LoginWithMicrosoft(string? returnUrl = null)
        {
            var redirectUri = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : Url.Action("Index", "Home");

            _logger.LogInformation("Initiating Microsoft OpenID Connect challenge with RedirectUri {RedirectUri}.", redirectUri);

            return Challenge(new AuthenticationProperties { RedirectUri = redirectUri },
                OpenIdConnectDefaults.AuthenticationScheme);
        }

        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            HttpContext.Session.Remove(PupAuthHelper.SessionKeyUserId);
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["ToastSuccess"] = "Logged out safely.";
            return RedirectToAction("Index", "Home");
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            TempData["ToastError"] = "Access denied. Please sign in with a valid @iskolarngbayan.pup.edu.ph email.";
            return RedirectToAction("Index", "Home");
        }
    }
}
