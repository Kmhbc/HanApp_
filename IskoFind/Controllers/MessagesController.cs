using Microsoft.AspNetCore.Mvc;
using IskoFind.Models;
using IskoFind.Services;

namespace IskoFind.Controllers
{
    public class MessagesController : Controller
    {
        private StudentUser? GetCurrentUser() => PupAuthHelper.ResolveCurrentUser(HttpContext, User);

        [HttpGet]
        public IActionResult Index(string? id = null)
        {
            var user = GetCurrentUser();
            if (user == null)
            {
                TempData["ToastError"] = "Please sign in with your PUP email to access Messages.";
                return RedirectToAction("Index", "Home");
            }

            var myConversations = IskoFindStore.Conversations
                .Where(c => c.Participants.Contains(user.Id) || user.Role == "admin")
                .ToList();

            var active = !string.IsNullOrEmpty(id)
                ? myConversations.FirstOrDefault(c => c.Id == id)
                : myConversations.FirstOrDefault();

            if (active != null && active.UnreadByUserIds.Contains(user.Id))
            {
                active.UnreadByUserIds.Remove(user.Id);
            }

            var activeItem = active != null
                ? IskoFindStore.Items.FirstOrDefault(i => i.Id == active.ItemId)
                : null;

            var otherId = active?.Participants.FirstOrDefault(p => p != user.Id);
            var otherUser = otherId != null
                ? IskoFindStore.Users.FirstOrDefault(u => u.Id == otherId)
                : null;

            var claimant = active != null
                ? IskoFindStore.Users.FirstOrDefault(u => u.Id == active.InitiatorId) ?? user
                : user;

            var vm = new MessagesViewModel
            {
                CurrentUser = user,
                Conversations = myConversations,
                ActiveConversation = active,
                ActiveItem = activeItem,
                OtherParticipant = otherUser,
                ClaimantUser = claimant,
                UnreadMessagesCount = IskoFindStore.GetUnreadCount(user.Id)
            };

            return View(vm);
        }

        [HttpGet]
        public IActionResult StartThread(string itemId)
        {
            var user = GetCurrentUser();
            if (user == null)
            {
                TempData["ToastError"] = "Please sign in first to start a claim or found handover chat.";
                return RedirectToAction("Index", "Home");
            }

            var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == itemId);
            if (item == null)
            {
                TempData["ToastError"] = "Item post was not found.";
                return RedirectToAction("Index", "Home");
            }

            var existing = IskoFindStore.Conversations.FirstOrDefault(c =>
                c.ItemId == item.Id && c.Participants.Contains(user.Id));

            if (existing != null)
            {
                return RedirectToAction("Index", new { id = existing.Id });
            }

            var isFoundPost = IskoFindStore.NormalizeType(item.Type) == "found";
            var actionWord = isFoundPost ? "Claim" : "Found";

            var conv = new Conversation
            {
                Id = "conv_" + Guid.NewGuid().ToString("N")[..8],
                ItemId = item.Id,
                InitiatorId = user.Id,
                Participants = new List<string> { user.Id, item.UserId }.Distinct().ToList(),
                HandoverStatus = "Awaiting ID Check",
                UnreadByUserIds = new List<string> { item.UserId },
                SubmittedPupIdNumber = user.StudentNumber,
                SubmittedPupIdName = user.FullName,
                Messages = new List<ChatMessage>
                {
                    new ChatMessage
                    {
                        SenderId = "system",
                        IsSystemMessage = true,
                        Text = $"{actionWord} handover thread opened for '{item.Title}' ({item.Location}). Use 'Verify PUP ID' to confirm official PUP identity before campus meetup.",
                        Timestamp = DateTime.UtcNow
                    }
                }
            };

            IskoFindStore.Conversations.Insert(0, conv);

            if (item.Status == "Found" || item.Status == "Lost")
            {
                item.Status = "Pending Claim";
                item.ModerationStatus = "Pending Verification";
            }

            IskoFindStore.Claims.Insert(0, new ClaimRequest
            {
                ItemId = item.Id,
                ClaimantId = isFoundPost ? user.Id : item.UserId,
                FinderId = isFoundPost ? item.UserId : user.Id,
                ConversationId = conv.Id,
                Explanation = $"{actionWord} initiated via Hanapp direct chat.",
                UniqueDetails = item.IdentifyingFeatures,
                LostDateLocation = $"{item.Date} at {item.Location}",
                SubmittedPupIdNumber = user.StudentNumber,
                SubmittedPupIdName = user.FullName,
                Status = "Pending"
            });

            TempData["ToastSuccess"] = $"{actionWord} chat started! Present or verify PUP ID inside the thread.";
            return RedirectToAction("Index", new { id = conv.Id });
        }

        [HttpPost]
        public IActionResult Send(string conversationId, string text)
        {
            var user = GetCurrentUser();
            if (user == null) return RedirectToAction("Index", "Home");

            var conv = IskoFindStore.Conversations.FirstOrDefault(c => c.Id == conversationId);
            if (conv == null || string.IsNullOrWhiteSpace(text))
            {
                return RedirectToAction("Index", new { id = conversationId });
            }

            conv.Messages.Add(new ChatMessage
            {
                SenderId = user.Id,
                Text = text.Trim(),
                Timestamp = DateTime.UtcNow
            });

            foreach (var p in conv.Participants.Where(p => p != user.Id))
            {
                if (!conv.UnreadByUserIds.Contains(p))
                {
                    conv.UnreadByUserIds.Add(p);
                }
            }

            return RedirectToAction("Index", new { id = conv.Id });
        }

        [HttpPost]
        public IActionResult SubmitIdVerification(
            string conversationId,
            string submittedPupIdNumber,
            string submittedPupIdName,
            IFormFile? idPhotoFile)
        {
            var user = GetCurrentUser();
            if (user == null) return RedirectToAction("Index", "Home");

            var conv = IskoFindStore.Conversations.FirstOrDefault(c => c.Id == conversationId);
            if (conv == null) return RedirectToAction("Index");

            if (string.IsNullOrWhiteSpace(submittedPupIdNumber) || string.IsNullOrWhiteSpace(submittedPupIdName))
            {
                TempData["ToastError"] = "Please enter both the PUP Student ID Number and Name shown on the ID.";
                return RedirectToAction("Index", new { id = conversationId });
            }

            conv.SubmittedPupIdNumber = submittedPupIdNumber.Trim();
            conv.SubmittedPupIdName = submittedPupIdName.Trim();

            if (idPhotoFile != null && idPhotoFile.Length > 0)
            {
                using var ms = new MemoryStream();
                idPhotoFile.CopyTo(ms);
                conv.SubmittedPupIdPhoto = $"data:{idPhotoFile.ContentType};base64,{Convert.ToBase64String(ms.ToArray())}";
            }

            var claim = IskoFindStore.Claims.FirstOrDefault(c => c.ConversationId == conv.Id);
            if (claim != null)
            {
                claim.SubmittedPupIdNumber = conv.SubmittedPupIdNumber;
                claim.SubmittedPupIdName = conv.SubmittedPupIdName;
                if (!string.IsNullOrEmpty(conv.SubmittedPupIdPhoto))
                {
                    claim.SubmittedPupIdPhoto = conv.SubmittedPupIdPhoto;
                }
            }

            conv.Messages.Add(new ChatMessage
            {
                SenderId = "system",
                IsSystemMessage = true,
                Text = $"{user.FullName} submitted PUP ID details ({conv.SubmittedPupIdName} • {conv.SubmittedPupIdNumber}) for verification.",
                Timestamp = DateTime.UtcNow
            });

            TempData["ToastSuccess"] = "PUP ID verification details submitted!";
            return RedirectToAction("Index", new { id = conv.Id });
        }

        [HttpPost]
        public IActionResult VerifyHandover(string conversationId, string targetStatus = "Verified")
        {
            var user = GetCurrentUser();
            if (user == null) return RedirectToAction("Index", "Home");

            var conv = IskoFindStore.Conversations.FirstOrDefault(c => c.Id == conversationId);
            if (conv == null) return RedirectToAction("Index");

            conv.IdConfirmedByPoster = true;
            conv.HandoverStatus = targetStatus == "Completed" ? "Completed" : "Verified";

            var item = IskoFindStore.Items.FirstOrDefault(i => i.Id == conv.ItemId);
            var claim = IskoFindStore.Claims.FirstOrDefault(c => c.ConversationId == conv.Id);

            if (claim != null)
            {
                claim.IdVerifiedMatch = true;
                claim.IsDisputed = false;
                claim.Status = "Approved";
            }

            if (conv.HandoverStatus == "Completed" && item != null)
            {
                item.Status = "Reunited";
                item.ModerationStatus = "Archived";
            }

            conv.Messages.Add(new ChatMessage
            {
                SenderId = "system",
                IsSystemMessage = true,
                Text = conv.HandoverStatus == "Completed"
                    ? $"Handover marked Completed by {user.FullName}! Item status updated to Reunited."
                    : $"Official PUP ID verified as matching by {user.FullName}. Handover status: Verified.",
                Timestamp = DateTime.UtcNow
            });

            TempData["ToastSuccess"] = $"Handover status updated to {conv.HandoverStatus}!";
            return RedirectToAction("Index", new { id = conv.Id });
        }

        [HttpPost]
        public IActionResult FlagDispute(string conversationId, string reason = "ID mismatch or disputed ownership")
        {
            var user = GetCurrentUser();
            if (user == null) return RedirectToAction("Index", "Home");

            var conv = IskoFindStore.Conversations.FirstOrDefault(c => c.Id == conversationId);
            if (conv == null) return RedirectToAction("Index");

            conv.IsDisputed = true;
            var claim = IskoFindStore.Claims.FirstOrDefault(c => c.ConversationId == conv.Id);
            if (claim != null)
            {
                claim.IsDisputed = true;
                claim.DisputeReason = reason;
                claim.Status = "Disputed";
            }

            conv.Messages.Add(new ChatMessage
            {
                SenderId = "system",
                IsSystemMessage = true,
                Text = $"⚠️ Claim escalated to OSAS Moderator Audit by {user.FullName}: {reason}",
                Timestamp = DateTime.UtcNow
            });

            TempData["ToastSuccess"] = "Claim escalated to Admin Moderation Audit.";
            return RedirectToAction("Index", new { id = conv.Id });
        }
    }
}
