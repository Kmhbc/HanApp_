using Microsoft.AspNetCore.Mvc;
using IskoFind.Models;
using IskoFind.Services;

namespace IskoFind.Controllers
{
    public class AdminController : Controller
    {
        private StudentUser? GetCurrentUser() => PupAuthHelper.ResolveCurrentUser(HttpContext, User);

        private IActionResult? GuardModerator(out StudentUser? user)
        {
            user = GetCurrentUser();
            if (user == null || user.Role != "admin")
            {
                TempData["ToastError"] = "Moderator access required. Enable Moderator View in your Profile or sign in as Moderator.";
                return RedirectToAction("Index", "Home");
            }
            return null;
        }

        [HttpGet]
        public IActionResult Index(string status = "all")
        {
            var redirect = GuardModerator(out var user);
            if (redirect != null) return redirect;

            var items = IskoFindStore.Items.AsEnumerable();
            if (status != "all")
            {
                items = items.Where(i => i.ModerationStatus.Equals(status, StringComparison.OrdinalIgnoreCase));
            }

            var vm = new AdminDashboardViewModel
            {
                CurrentUser = user!,
                AllItems = items.OrderByDescending(i => i.CreatedAt).ToList(),
                StatusFilter = status,
                ActivePostsCount = IskoFindStore.Items.Count(i => i.ModerationStatus == "Active" && !i.IsHidden),
                PendingClaimsCount = IskoFindStore.Claims.Count(c => c.Status == "Pending" || c.Status == "Disputed"),
                FlaggedReportsCount = IskoFindStore.Items.Count(i => i.ModerationStatus == "Flagged"),
                ReunitedItemsCount = IskoFindStore.Items.Count(i => i.Status == "Reunited" || i.Status == "Successfully Returned"),
                UnreadMessagesCount = IskoFindStore.GetUnreadCount(user!.Id)
            };

            return View(vm);
        }

        [HttpPost]
        public IActionResult ApprovePost(string itemId)
        {
            var redirect = GuardModerator(out _);
            if (redirect != null) return redirect;

            var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == itemId);
            if (item != null)
            {
                item.ModerationStatus = "Active";
                item.IsHidden = false;
                item.FlagReason = string.Empty;
                TempData["ToastSuccess"] = $"Approved '{item.Title}'.";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult EditPost(string itemId, string title, string location, string status, string moderationStatus)
        {
            var redirect = GuardModerator(out _);
            if (redirect != null) return redirect;

            var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == itemId);
            if (item != null)
            {
                if (!string.IsNullOrWhiteSpace(title)) item.Title = title.Trim();
                if (!string.IsNullOrWhiteSpace(location)) item.Location = location.Trim();
                if (!string.IsNullOrWhiteSpace(status)) item.Status = status.Trim();
                if (!string.IsNullOrWhiteSpace(moderationStatus)) item.ModerationStatus = moderationStatus.Trim();
                TempData["ToastSuccess"] = $"Updated post '{item.Title}'.";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult ToggleHidePost(string itemId)
        {
            var redirect = GuardModerator(out _);
            if (redirect != null) return redirect;

            var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == itemId);
            if (item != null)
            {
                item.IsHidden = !item.IsHidden;
                if (item.IsHidden) item.ModerationStatus = "Archived";
                TempData["ToastSuccess"] = item.IsHidden ? $"Hidden '{item.Title}' from feed." : $"Restored '{item.Title}' to feed.";
            }
            return RedirectToAction("Index");
        }

        [HttpPost]
        public IActionResult DeletePost(string itemId)
        {
            var redirect = GuardModerator(out _);
            if (redirect != null) return redirect;

            var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == itemId);
            if (item != null)
            {
                IskoFindStore.Items.Remove(item);
                TempData["ToastSuccess"] = $"Deleted post '{item.Title}'.";
            }
            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult Audit()
        {
            var redirect = GuardModerator(out var user);
            if (redirect != null) return redirect;

            var vm = new AdminAuditViewModel
            {
                CurrentUser = user!,
                Claims = IskoFindStore.Claims.OrderByDescending(c => c.CreatedAt).ToList(),
                HandoverChats = IskoFindStore.Conversations.ToList(),
                Users = IskoFindStore.Users.ToList(),
                UnreadMessagesCount = IskoFindStore.GetUnreadCount(user!.Id)
            };

            return View(vm);
        }

        [HttpPost]
        public IActionResult ResolveClaim(string claimId, string decision)
        {
            var redirect = GuardModerator(out _);
            if (redirect != null) return redirect;

            var claim = IskoFindStore.Claims.FirstOrDefault(c => c.Id == claimId);
            if (claim != null)
            {
                var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == claim.ItemId);
                var conv = IskoFindStore.Conversations.FirstOrDefault(c => c.Id == claim.ConversationId);

                if (decision == "Approve")
                {
                    claim.Status = "Approved";
                    claim.IdVerifiedMatch = true;
                    claim.IsDisputed = false;
                    if (conv != null) conv.HandoverStatus = "Verified";
                    if (item != null) item.ModerationStatus = "Active";
                    TempData["ToastSuccess"] = "Claim verified & approved!";
                }
                else
                {
                    claim.Status = "Rejected";
                    claim.IsDisputed = false;
                    if (item != null && item.Status == "Pending Claim")
                    {
                        item.Status = IskoFindStore.NormalizeType(item.Type) == "found" ? "Found" : "Lost";
                        item.ModerationStatus = "Active";
                    }
                    TempData["ToastSuccess"] = "Claim rejected and item reopened.";
                }
            }
            return RedirectToAction("Audit");
        }

        [HttpPost]
        public IActionResult WarnUser(string userId, string warningMessage)
        {
            var redirect = GuardModerator(out _);
            if (redirect != null) return redirect;

            var target = IskoFindStore.Users.FirstOrDefault(u => u.Id == userId);
            if (target != null)
            {
                var msg = string.IsNullOrWhiteSpace(warningMessage)
                    ? "Official OSAS Warning: Please adhere to Hanapp verification & handover guidelines."
                    : warningMessage.Trim();
                target.Warnings.Add(msg);
                TempData["ToastSuccess"] = $"Issued warning to {target.FullName}.";
            }
            return RedirectToAction("Audit");
        }

        [HttpPost]
        public IActionResult ToggleSuspendUser(string userId)
        {
            var redirect = GuardModerator(out var current);
            if (redirect != null) return redirect;

            var target = IskoFindStore.Users.FirstOrDefault(u => u.Id == userId);
            if (target != null && target.Id != current!.Id)
            {
                target.Suspended = !target.Suspended;
                TempData["ToastSuccess"] = target.Suspended
                    ? $"Suspended account {target.FullName}."
                    : $"Reinstated account {target.FullName}.";
            }
            return RedirectToAction("Audit");
        }
    }
}
