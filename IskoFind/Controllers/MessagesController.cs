using IskoFind.Data;
using IskoFind.Models;
using IskoFind.Models.Entities;
using IskoFind.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IskoFind.Controllers
{
    public class MessagesController : Controller
    {
        private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".gif"
        };

        private const long MaxUploadBytes = 5 * 1024 * 1024; // 5 MB

        private readonly ApplicationDbContext _dbContext;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly IWebHostEnvironment _environment;

        public MessagesController(
            ApplicationDbContext dbContext,
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IWebHostEnvironment environment)
        {
            _dbContext = dbContext;
            _userManager = userManager;
            _roleManager = roleManager;
            _environment = environment;
        }

        private Task<ApplicationUser?> GetCurrentUserAsync() =>
            PupAuthHelper.ResolveCurrentUserAsync(
                HttpContext,
                User,
                _dbContext,
                _userManager,
                _roleManager);

        private async Task<int> GetUnreadCountAsync(string userId)
        {
            return await _dbContext.ConversationParticipants
                .CountAsync(cp => cp.UserId == userId && cp.HasUnread);
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? id = null)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
            {
                TempData["ToastError"] = "Please sign in with your PUP email to access Messages.";
                return RedirectToAction("Index", "Home");
            }

            var isModerator = await _userManager.IsInRoleAsync(user, PupAuthHelper.RoleAdmin);

            IQueryable<Conversation> convQuery = _dbContext.Conversations
                .Include(c => c.Item)
                    .ThenInclude(i => i.Images)
                .Include(c => c.Initiator)
                .Include(c => c.Participants)
                    .ThenInclude(p => p.User)
                .Include(c => c.Messages.OrderBy(m => m.SentAt))
                    .ThenInclude(m => m.Sender)
                .Include(c => c.Claims);

            if (!isModerator)
            {
                convQuery = convQuery.Where(c => c.Participants.Any(p => p.UserId == user.Id));
            }

            var myConversations = await convQuery
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync();

            var active = id.HasValue
                ? myConversations.FirstOrDefault(c => c.ConversationId == id.Value)
                : myConversations.FirstOrDefault();

            if (active != null)
            {
                var myParticipant = active.Participants.FirstOrDefault(p => p.UserId == user.Id);
                if (myParticipant != null && myParticipant.HasUnread)
                {
                    myParticipant.HasUnread = false;
                    myParticipant.LastReadAt = DateTime.UtcNow;
                    await _dbContext.SaveChangesAsync();
                }
            }

            var otherParticipant = active?.Participants
                .FirstOrDefault(p => p.UserId != user.Id)?.User;

            var activeClaim = active?.Claims
                .OrderByDescending(c => c.CreatedAt)
                .FirstOrDefault();

            var vm = new MessagesViewModel
            {
                CurrentUser = user,
                Conversations = myConversations,
                ActiveConversation = active,
                ActiveItem = active?.Item,
                ActiveClaim = activeClaim,
                OtherParticipant = otherParticipant,
                ClaimantUser = active?.Initiator ?? user,
                UnreadMessagesCount = await GetUnreadCountAsync(user.Id),
                IsModerator = isModerator
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> StartThread(int itemId)
        {
            var user = await GetCurrentUserAsync();
            if (user == null)
            {
                TempData["ToastError"] = "Please sign in first to start a claim or found handover chat.";
                return RedirectToAction("Index", "Home");
            }

            var item = await _dbContext.Items
                .FirstOrDefaultAsync(i => i.ItemId == itemId && !i.IsHidden);

            if (item == null)
            {
                TempData["ToastError"] = "Item post was not found.";
                return RedirectToAction("Index", "Home");
            }

            if (item.UserId == user.Id)
            {
                TempData["ToastError"] = "You cannot start a claim thread on your own listing.";
                return RedirectToAction("Index", "Home");
            }

            var existing = await _dbContext.Conversations
                .FirstOrDefaultAsync(c =>
                    c.ItemId == item.ItemId &&
                    c.Participants.Any(p => p.UserId == user.Id));

            if (existing != null)
            {
                return RedirectToAction("Index", new { id = existing.ConversationId });
            }

            var isFoundPost = PupAuthHelper.NormalizeItemType(item.ItemType) == "found";
            var actionWord = isFoundPost ? "Claim" : "Found";
            var now = DateTime.UtcNow;

            var conv = new Conversation
            {
                ItemId = item.ItemId,
                InitiatorId = user.Id,
                HandoverStatus = "Awaiting ID Check",
                CreatedAt = now,
                Participants = new List<ConversationParticipant>
                {
                    new()
                    {
                        UserId = user.Id,
                        JoinedAt = now,
                        LastReadAt = now,
                        HasUnread = false
                    },
                    new()
                    {
                        UserId = item.UserId,
                        JoinedAt = now,
                        HasUnread = true
                    }
                },
                Messages = new List<Message>
                {
                    new()
                    {
                        SenderId = null,
                        IsSystemMessage = true,
                        MessageContent = $"{actionWord} handover thread opened for '{item.Title}' ({item.Location}). Use 'Verify PUP ID' to confirm official PUP identity before campus meetup.",
                        SentAt = now
                    }
                }
            };

            _dbContext.Conversations.Add(conv);
            await _dbContext.SaveChangesAsync();

            if (item.Status == "Found" || item.Status == "Lost")
            {
                item.Status = "Pending Claim";
                item.ModerationStatus = "Pending Verification";
                item.UpdatedAt = now;
            }

            _dbContext.Claims.Add(new Claim
            {
                ItemId = item.ItemId,
                ClaimantId = isFoundPost ? user.Id : item.UserId,
                FinderId = isFoundPost ? item.UserId : user.Id,
                ConversationId = conv.ConversationId,
                Explanation = $"{actionWord} initiated via Hanapp direct chat.",
                UniqueDetails = item.IdentifyingFeatures,
                LostDateLocation = $"{item.DateOccurred:yyyy-MM-dd} at {item.Location}",
                SubmittedPupIdNumber = user.StudentNumber,
                SubmittedPupIdName = user.FullName,
                Status = "Pending",
                CreatedAt = now
            });

            _dbContext.Notifications.Add(new Notification
            {
                UserId = item.UserId,
                Type = "Claim",
                Title = $"New {actionWord} Inquiry",
                Message = $"{user.FullName} started a handover thread for '{item.Title}'.",
                ReferenceType = "Conversation",
                ReferenceId = conv.ConversationId,
                IsRead = false,
                CreatedAt = now
            });

            await _dbContext.SaveChangesAsync();

            TempData["ToastSuccess"] = $"{actionWord} chat started! Present or verify PUP ID inside the thread.";
            return RedirectToAction("Index", new { id = conv.ConversationId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Send(int conversationId, string text)
        {
            var user = await GetCurrentUserAsync();
            if (user == null) return RedirectToAction("Index", "Home");

            if (string.IsNullOrWhiteSpace(text))
            {
                return RedirectToAction("Index", new { id = conversationId });
            }

            var conv = await _dbContext.Conversations
                .Include(c => c.Participants)
                .FirstOrDefaultAsync(c => c.ConversationId == conversationId);

            if (conv == null)
            {
                return RedirectToAction("Index");
            }

            var isModerator = await _userManager.IsInRoleAsync(user, PupAuthHelper.RoleAdmin);
            var isParticipant = conv.Participants.Any(p => p.UserId == user.Id);
            if (!isParticipant && !isModerator)
            {
                TempData["ToastError"] = "You are not a participant in this conversation.";
                return RedirectToAction("Index");
            }

            var now = DateTime.UtcNow;
            _dbContext.Messages.Add(new Message
            {
                ConversationId = conv.ConversationId,
                SenderId = user.Id,
                IsSystemMessage = false,
                MessageContent = text.Trim(),
                SentAt = now
            });

            foreach (var participant in conv.Participants)
            {
                if (participant.UserId == user.Id)
                {
                    participant.HasUnread = false;
                    participant.LastReadAt = now;
                }
                else
                {
                    participant.HasUnread = true;
                }
            }

            await _dbContext.SaveChangesAsync();
            return RedirectToAction("Index", new { id = conv.ConversationId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SubmitIdVerification(
            int conversationId,
            string submittedPupIdNumber,
            string submittedPupIdName,
            IFormFile? idPhotoFile)
        {
            var user = await GetCurrentUserAsync();
            if (user == null) return RedirectToAction("Index", "Home");

            var conv = await _dbContext.Conversations
                .Include(c => c.Item)
                .Include(c => c.Participants)
                .Include(c => c.Claims)
                .FirstOrDefaultAsync(c => c.ConversationId == conversationId);

            if (conv == null) return RedirectToAction("Index");

            var isModerator = await _userManager.IsInRoleAsync(user, PupAuthHelper.RoleAdmin);
            if (!conv.Participants.Any(p => p.UserId == user.Id) && !isModerator)
            {
                TempData["ToastError"] = "You are not authorized to submit verification on this thread.";
                return RedirectToAction("Index");
            }

            if (string.IsNullOrWhiteSpace(submittedPupIdNumber) || string.IsNullOrWhiteSpace(submittedPupIdName))
            {
                TempData["ToastError"] = "Please enter both the PUP Student ID Number and Name shown on the ID.";
                return RedirectToAction("Index", new { id = conversationId });
            }

            string? savedProofPath = null;
            if (idPhotoFile != null && idPhotoFile.Length > 0)
            {
                var ext = Path.GetExtension(idPhotoFile.FileName);
                if (string.IsNullOrWhiteSpace(ext) || !AllowedImageExtensions.Contains(ext))
                {
                    TempData["ToastError"] = "Only JPG, PNG, WEBP, or GIF images are allowed for ID proof.";
                    return RedirectToAction("Index", new { id = conversationId });
                }

                if (idPhotoFile.Length > MaxUploadBytes)
                {
                    TempData["ToastError"] = "ID verification image must not exceed 5 MB.";
                    return RedirectToAction("Index", new { id = conversationId });
                }

                savedProofPath = await SaveProofImageAsync(idPhotoFile);
            }

            var cleanIdNumber = submittedPupIdNumber.Trim();
            var cleanIdName = submittedPupIdName.Trim();
            var now = DateTime.UtcNow;

            var claim = conv.Claims.OrderByDescending(c => c.CreatedAt).FirstOrDefault();
            if (claim == null)
            {
                var isFoundPost = PupAuthHelper.NormalizeItemType(conv.Item.ItemType) == "found";
                claim = new Claim
                {
                    ItemId = conv.ItemId,
                    ClaimantId = isFoundPost ? conv.InitiatorId : conv.Item.UserId,
                    FinderId = isFoundPost ? conv.Item.UserId : conv.InitiatorId,
                    ConversationId = conv.ConversationId,
                    Explanation = "Submitted PUP ID verification inside handover chat.",
                    UniqueDetails = conv.Item.IdentifyingFeatures,
                    LostDateLocation = $"{conv.Item.DateOccurred:yyyy-MM-dd} at {conv.Item.Location}",
                    Status = "Pending",
                    CreatedAt = now
                };
                _dbContext.Claims.Add(claim);
            }

            claim.SubmittedPupIdNumber = cleanIdNumber;
            claim.SubmittedPupIdName = cleanIdName;
            if (!string.IsNullOrEmpty(savedProofPath))
            {
                claim.ProofImagePath = savedProofPath;
            }

            _dbContext.Messages.Add(new Message
            {
                ConversationId = conv.ConversationId,
                SenderId = null,
                IsSystemMessage = true,
                MessageContent = $"{user.FullName} submitted PUP ID details ({cleanIdName} • {cleanIdNumber}) for verification.",
                SentAt = now
            });

            foreach (var participant in conv.Participants.Where(p => p.UserId != user.Id))
            {
                participant.HasUnread = true;
            }

            await _dbContext.SaveChangesAsync();
            TempData["ToastSuccess"] = "PUP ID verification details submitted!";
            return RedirectToAction("Index", new { id = conv.ConversationId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyHandover(int conversationId, string targetStatus = "Verified")
        {
            var user = await GetCurrentUserAsync();
            if (user == null) return RedirectToAction("Index", "Home");

            var conv = await _dbContext.Conversations
                .Include(c => c.Item)
                .Include(c => c.Participants)
                .Include(c => c.Claims)
                .FirstOrDefaultAsync(c => c.ConversationId == conversationId);

            if (conv == null) return RedirectToAction("Index");

            var isModerator = await _userManager.IsInRoleAsync(user, PupAuthHelper.RoleAdmin);
            var isParticipant = conv.Participants.Any(p => p.UserId == user.Id);
            if (!isParticipant && !isModerator)
            {
                TempData["ToastError"] = "You are not authorized to update this handover.";
                return RedirectToAction("Index");
            }

            var claim = conv.Claims.OrderByDescending(c => c.CreatedAt).FirstOrDefault();
            var isPosterOrFinder = conv.Item.UserId == user.Id || claim?.FinderId == user.Id;

            if (targetStatus != "Completed" && !isPosterOrFinder && !isModerator)
            {
                TempData["ToastError"] = "Only the item poster, finder, or an OSAS moderator can verify the claimant's PUP ID.";
                return RedirectToAction("Index", new { id = conv.ConversationId });
            }

            var now = DateTime.UtcNow;
            conv.IdConfirmedByPoster = true;
            conv.HandoverStatus = targetStatus == "Completed" ? "Completed" : "Verified";

            if (claim != null)
            {
                claim.IdVerifiedMatch = true;
                claim.IsDisputed = false;
                claim.Status = "Approved";
                if (isPosterOrFinder) claim.FinderConfirmed = true;
                if (claim.ClaimantId == user.Id || targetStatus == "Completed") claim.ClaimantConfirmed = true;
                if (targetStatus == "Completed") claim.ResolvedAt = now;
            }

            if (conv.HandoverStatus == "Completed")
            {
                conv.Item.Status = "Reunited";
                conv.Item.ModerationStatus = "Archived";
                conv.Item.UpdatedAt = now;
            }

            _dbContext.Messages.Add(new Message
            {
                ConversationId = conv.ConversationId,
                SenderId = null,
                IsSystemMessage = true,
                MessageContent = conv.HandoverStatus == "Completed"
                    ? $"Handover marked Completed by {user.FullName}! Item status updated to Reunited."
                    : $"Official PUP ID verified as matching by {user.FullName}. Handover status: Verified.",
                SentAt = now
            });

            foreach (var participant in conv.Participants.Where(p => p.UserId != user.Id))
            {
                participant.HasUnread = true;

                _dbContext.Notifications.Add(new Notification
                {
                    UserId = participant.UserId,
                    Type = "Handover",
                    Title = conv.HandoverStatus == "Completed" ? "Item Reunited" : "PUP ID Verified",
                    Message = $"{user.FullName} updated handover status for '{conv.Item.Title}' to {conv.HandoverStatus}.",
                    ReferenceType = "Conversation",
                    ReferenceId = conv.ConversationId,
                    IsRead = false,
                    CreatedAt = now
                });
            }

            await _dbContext.SaveChangesAsync();
            TempData["ToastSuccess"] = $"Handover status updated to {conv.HandoverStatus}!";
            return RedirectToAction("Index", new { id = conv.ConversationId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> FlagDispute(int conversationId, string reason = "ID mismatch or disputed ownership")
        {
            var user = await GetCurrentUserAsync();
            if (user == null) return RedirectToAction("Index", "Home");

            var conv = await _dbContext.Conversations
                .Include(c => c.Participants)
                .Include(c => c.Claims)
                .FirstOrDefaultAsync(c => c.ConversationId == conversationId);

            if (conv == null) return RedirectToAction("Index");

            var isModerator = await _userManager.IsInRoleAsync(user, PupAuthHelper.RoleAdmin);
            if (!conv.Participants.Any(p => p.UserId == user.Id) && !isModerator)
            {
                TempData["ToastError"] = "You are not authorized to escalate this thread.";
                return RedirectToAction("Index");
            }

            var cleanReason = string.IsNullOrWhiteSpace(reason)
                ? "ID mismatch or disputed ownership"
                : reason.Trim();

            var now = DateTime.UtcNow;
            conv.IsDisputed = true;

            var claim = conv.Claims.OrderByDescending(c => c.CreatedAt).FirstOrDefault();
            if (claim != null)
            {
                claim.IsDisputed = true;
                claim.DisputeReason = cleanReason;
                claim.Status = "Disputed";
            }

            _dbContext.Messages.Add(new Message
            {
                ConversationId = conv.ConversationId,
                SenderId = null,
                IsSystemMessage = true,
                MessageContent = $"⚠️ Claim escalated to OSAS Moderator Audit by {user.FullName}: {cleanReason}",
                SentAt = now
            });

            foreach (var participant in conv.Participants.Where(p => p.UserId != user.Id))
            {
                participant.HasUnread = true;
            }

            await _dbContext.SaveChangesAsync();
            TempData["ToastSuccess"] = "Claim escalated to Admin Moderation Audit.";
            return RedirectToAction("Index", new { id = conv.ConversationId });
        }

        private async Task<string> SaveProofImageAsync(IFormFile file)
        {
            var webRoot = string.IsNullOrWhiteSpace(_environment.WebRootPath)
                ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
                : _environment.WebRootPath;

            var uploadDir = Path.Combine(webRoot, "uploads", "claims");
            Directory.CreateDirectory(uploadDir);

            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            var fileName = $"{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(uploadDir, fileName);

            await using var stream = new FileStream(fullPath, FileMode.Create);
            await file.CopyToAsync(stream);

            return $"/uploads/claims/{fileName}";
        }
    }
}