using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using IskoFind.Models;
using IskoFind.Services;

namespace IskoFind.Controllers
{
    public class ProfileController : Controller
    {
        private StudentUser? GetCurrentUser() => PupAuthHelper.ResolveCurrentUser(HttpContext, User);

        [HttpGet]
        public IActionResult Index(string tab = "posts")
        {
            var user = GetCurrentUser();
            if (user == null)
            {
                TempData["ToastError"] = "Please sign in with your PUP email to view your Profile.";
                return RedirectToAction("Index", "Home");
            }

            var myPosts = IskoFindStore.Items
                .Where(i => i.UserId == user.Id)
                .OrderByDescending(i => i.CreatedAt)
                .ToList();

            var activePosts = myPosts
                .Where(i => i.Status != "Reunited" && i.Status != "Successfully Returned")
                .ToList();

            var resolvedHandovers = IskoFindStore.Items
                .Where(i => (i.UserId == user.Id ||
                             IskoFindStore.Claims.Any(c => c.ItemId == i.Id && c.ClaimantId == user.Id)) &&
                            (i.Status == "Reunited" || i.Status == "Successfully Returned"))
                .OrderByDescending(i => i.CreatedAt)
                .ToList();

            var claimHistory = IskoFindStore.Claims
                .Where(c => c.ClaimantId == user.Id || c.FinderId == user.Id)
                .OrderByDescending(c => c.CreatedAt)
                .ToList();

            var vm = new ProfileViewModel
            {
                CurrentUser = user,
                ActivePosts = activePosts,
                ClaimHistory = claimHistory,
                ResolvedHandovers = resolvedHandovers,
                TotalClaimedItems = IskoFindStore.Claims.Count(c => c.ClaimantId == user.Id),
                TotalFoundItems = myPosts.Count(i => IskoFindStore.NormalizeType(i.Type) == "found"),
                ActiveSubTab = tab,
                UnreadMessagesCount = IskoFindStore.GetUnreadCount(user.Id)
            };

            return View(vm);
        }

        /// <summary>
        /// Prototype convenience toggle allowing evaluation of Student vs. Moderator/Admin views.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> ToggleModeratorRole()
        {
            var user = GetCurrentUser();
            if (user == null) return RedirectToAction("Index", "Home");

            user.Role = user.Role == "admin" ? "student" : "admin";
            var principal = PupAuthHelper.BuildCookiePrincipal(user);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

            TempData["ToastSuccess"] = user.Role == "admin"
                ? "Moderator Mode enabled! You can now access the Admin dashboard."
                : "Switched back to Student view.";

            return RedirectToAction("Index");
        }
    }
}
