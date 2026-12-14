using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using IskoFind.Models;
using IskoFind.Services;

namespace IskoFind.Controllers
{
    public class HomeController : Controller
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<HomeController> _logger;

        public HomeController(IConfiguration configuration, ILogger<HomeController> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        private StudentUser? GetCurrentUser() => PupAuthHelper.ResolveCurrentUser(HttpContext, User);

        public IActionResult Index(
            string tab = "found",
            string search = "",
            string category = "all",
            string location = "all",
            string date = "")
        {
            var user = GetCurrentUser();
            var items = IskoFindStore.Items.Where(i => !i.IsHidden);

            if (user != null)
            {
                if (tab == "lost" || tab == "missing")
                {
                    items = items.Where(i => IskoFindStore.NormalizeType(i.Type) == "lost");
                    tab = "lost";
                }
                else if (tab == "found")
                {
                    items = items.Where(i => IskoFindStore.NormalizeType(i.Type) == "found");
                }
                else if (tab == "reunited")
                {
                    items = items.Where(i => i.Status == "Reunited" || i.Status == "Successfully Returned");
                }
                else
                {
                    tab = "all";
                }

                if (!string.IsNullOrWhiteSpace(search))
                {
                    items = items.Where(i =>
                        i.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                        i.Description.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                        i.IdentifyingFeatures.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                        i.Location.Contains(search, StringComparison.OrdinalIgnoreCase));
                }

                if (!string.IsNullOrWhiteSpace(category) && category != "all")
                    items = items.Where(i => i.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

                if (!string.IsNullOrWhiteSpace(location) && location != "all")
                    items = items.Where(i => i.Location.Equals(location, StringComparison.OrdinalIgnoreCase));

                if (!string.IsNullOrWhiteSpace(date))
                    items = items.Where(i => i.Date == date);
            }

            var vm = new DashboardViewModel
            {
                CurrentUser = user,
                Items = items.OrderByDescending(i => i.CreatedAt).ToList(),
                Claims = IskoFindStore.Claims,
                Conversations = IskoFindStore.Conversations,
                ActiveTab = tab,
                SearchQuery = search,
                CategoryFilter = category,
                LocationFilter = location,
                DateFilter = date,
                UnreadMessagesCount = IskoFindStore.GetUnreadCount(user?.Id),
                AzureAdConfigured = PupAuthHelper.IsAzureAdConfigured(_configuration)
            };

            return View(vm);
        }

        [HttpPost]
        public async Task<IActionResult> Login(string email, string password)
        {
            var identifier = email?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(identifier))
            {
                const string msg = "Please enter your PUP WebMail or Student Number.";
                TempData["ToastError"] = msg;
                TempData["LoginError"] = msg;
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(password))
            {
                const string msg = "Please enter your password.";
                TempData["ToastError"] = msg;
                TempData["LoginError"] = msg;
                return RedirectToAction("Index");
            }

            StudentUser? user;
            if (identifier.Contains('@'))
            {
                if (!PupAuthHelper.IsValidPupStudentEmail(identifier))
                {
                    _logger.LogWarning("Rejected login attempt for non-@iskolarngbayan.pup.edu.ph email: {Email}", identifier);
                    const string msg = "Only official @iskolarngbayan.pup.edu.ph email accounts are allowed.";
                    TempData["ToastError"] = msg;
                    TempData["LoginError"] = msg;
                    return RedirectToAction("Index");
                }

                user = PupAuthHelper.FindOrCreateInMemoryUser(identifier);
            }
            else
            {
                user = IskoFindStore.Users.FirstOrDefault(u =>
                    u.StudentNumber.Equals(identifier, StringComparison.OrdinalIgnoreCase));

                if (user == null)
                {
                    _logger.LogWarning("Rejected login attempt for unknown Student Number: {StudentNumber}", identifier);
                    const string msg = "No account found with that Student Number. Use your @iskolarngbayan.pup.edu.ph WebMail or Sign in with Microsoft.";
                    TempData["ToastError"] = msg;
                    TempData["LoginError"] = msg;
                    return RedirectToAction("Index");
                }
            }

            if (user.Suspended)
            {
                const string msg = "This account is currently suspended by OSAS Moderation.";
                TempData["ToastError"] = msg;
                TempData["LoginError"] = msg;
                return RedirectToAction("Index");
            }

            var principal = PupAuthHelper.BuildCookiePrincipal(user);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties { IsPersistent = false });

            HttpContext.Session.SetString(PupAuthHelper.SessionKeyUserId, user.Id);
            TempData["ToastSuccess"] = $"Mabuhay, {user.FullName}!";
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> Register(StudentUser model)
        {
            var trimmedEmail = model.Email?.Trim() ?? string.Empty;
            if (!PupAuthHelper.IsValidPupStudentEmail(trimmedEmail))
            {
                TempData["ToastError"] = "Please use an official PUP institutional email (@iskolarngbayan.pup.edu.ph).";
                return RedirectToAction("Index");
            }

            model.Email = trimmedEmail;
            model.Id = "u_" + Guid.NewGuid().ToString("N")[..8];
            model.Verified = true;
            model.Avatar = $"https://api.dicebear.com/7.x/avataaars/svg?seed={Uri.EscapeDataString(model.FullName)}";
            IskoFindStore.Users.Add(model);

            var principal = PupAuthHelper.BuildCookiePrincipal(model);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
            HttpContext.Session.SetString(PupAuthHelper.SessionKeyUserId, model.Id);

            TempData["ToastSuccess"] = "PUP Webmail verified! Welcome to Hanapp.";
            return RedirectToAction("Index");
        }

        public async Task<IActionResult> Logout()
        {
            HttpContext.Session.Remove(PupAuthHelper.SessionKeyUserId);
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["ToastSuccess"] = "Logged out safely.";
            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult Favorites()
        {
            var user = GetCurrentUser();
            if (user == null)
            {
                TempData["ToastError"] = "Please sign in with your PUP email to view Favorites.";
                return RedirectToAction("Index");
            }

            var savedItems = IskoFindStore.Items
                .Where(i => !i.IsHidden && user.SavedPosts.Contains(i.Id))
                .OrderByDescending(i => i.CreatedAt)
                .ToList();

            var vm = new DashboardViewModel
            {
                CurrentUser = user,
                Items = savedItems,
                UnreadMessagesCount = IskoFindStore.GetUnreadCount(user.Id)
            };

            return View(vm);
        }

        [HttpPost]
        public IActionResult ToggleBookmark(string itemId, string? returnUrl = null)
        {
            var user = GetCurrentUser();
            if (user == null) return RedirectToAction("Index");

            if (user.SavedPosts.Contains(itemId))
            {
                user.SavedPosts.Remove(itemId);
                TempData["ToastSuccess"] = "Removed post from Favorites.";
            }
            else
            {
                user.SavedPosts.Add(itemId);
                TempData["ToastSuccess"] = "Saved post to Favorites!";
            }

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult Create(string type = "lost")
        {
            var user = GetCurrentUser();
            if (user == null)
            {
                TempData["ToastError"] = "Please sign in first to create a report.";
                return RedirectToAction("Index");
            }

            var vm = new CreatePostViewModel
            {
                CurrentUser = user,
                Item = new LostFoundItem
                {
                    Type = IskoFindStore.NormalizeType(type),
                    Date = DateTime.Now.ToString("yyyy-MM-dd"),
                    Time = DateTime.Now.ToString("HH:mm")
                },
                UnreadMessagesCount = IskoFindStore.GetUnreadCount(user.Id)
            };

            return View(vm);
        }

        [HttpPost]
        public IActionResult Create(CreatePostViewModel vm, IFormFile? photoFile)
        {
            var user = GetCurrentUser();
            if (user == null)
            {
                TempData["ToastError"] = "Please sign in first to publish a report.";
                return RedirectToAction("Index");
            }

            var item = vm.Item ?? new LostFoundItem();
            if (string.IsNullOrWhiteSpace(item.Description) && !string.IsNullOrWhiteSpace(item.IdentifyingFeatures))
            {
                item.Description = item.IdentifyingFeatures.Trim();
            }

            ModelState.Clear();
            if (string.IsNullOrWhiteSpace(item.Title)) ModelState.AddModelError("Item.Title", "Item Name is required.");
            if (string.IsNullOrWhiteSpace(item.Category)) ModelState.AddModelError("Item.Category", "Category is required.");
            if (string.IsNullOrWhiteSpace(item.Location)) ModelState.AddModelError("Item.Location", "Location Last Seen/Found is required.");
            if (string.IsNullOrWhiteSpace(item.Date)) ModelState.AddModelError("Item.Date", "Date is required.");
            if (string.IsNullOrWhiteSpace(item.Time)) ModelState.AddModelError("Item.Time", "Time is required.");
            if (string.IsNullOrWhiteSpace(item.IdentifyingFeatures)) ModelState.AddModelError("Item.IdentifyingFeatures", "Identifying Features are required.");

            if (!ModelState.IsValid)
            {
                vm.CurrentUser = user;
                vm.UnreadMessagesCount = IskoFindStore.GetUnreadCount(user.Id);
                TempData["ToastError"] = "Please fill in all required fields before submitting.";
                return View(vm);
            }

            item.Id = "item_" + Guid.NewGuid().ToString("N")[..8];
            item.UserId = user.Id;
            item.Type = IskoFindStore.NormalizeType(item.Type);
            item.Status = item.Type == "found" ? "Found" : "Lost";
            item.ModerationStatus = "Active";
            item.CreatedAt = DateTime.UtcNow;

            if (photoFile != null && photoFile.Length > 0)
            {
                using var ms = new MemoryStream();
                photoFile.CopyTo(ms);
                var base64 = Convert.ToBase64String(ms.ToArray());
                item.Image = $"data:{photoFile.ContentType};base64,{base64}";
            }

            IskoFindStore.Items.Insert(0, item);
            TempData["ToastSuccess"] = $"{(item.Type == "found" ? "Found" : "Lost")} item report published to the feed!";
            return RedirectToAction("Index", new { tab = item.Type });
        }

        [HttpPost]
        public IActionResult FlagItem(string itemId, string reason = "Suspicious post flagged by student")
        {
            var user = GetCurrentUser();
            if (user == null) return RedirectToAction("Index");

            var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == itemId);
            if (item != null)
            {
                item.ModerationStatus = "Flagged";
                item.FlagReason = string.IsNullOrWhiteSpace(reason) ? "Flagged for review" : reason.Trim();
                TempData["ToastSuccess"] = "Report flagged for OSAS Moderator review.";
            }

            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult MarkReturned(string itemId)
        {
            var user = GetCurrentUser();
            if (user == null) return RedirectToAction("Index");

            var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == itemId);
            if (item != null)
            {
                item.Status = "Reunited";
                item.ModerationStatus = "Archived";
                TempData["ToastSuccess"] = "Item marked as Reunited!";
            }
            return RedirectToAction("Index");
        }
    }
}
