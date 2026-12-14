using System.ComponentModel.DataAnnotations;

namespace IskoFind.Models
{
    public class StudentUser
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        [Required] public string FullName { get; set; } = string.Empty;
        [Required] public string StudentNumber { get; set; } = string.Empty;
        [Required, EmailAddress] public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Campus { get; set; } = "PUP Sta. Mesa (Main Campus)";
        public string College { get; set; } = string.Empty;
        public string ProgramYear { get; set; } = string.Empty;
        public string Role { get; set; } = "student"; // "student" or "admin"
        public bool Verified { get; set; } = true;
        public bool Suspended { get; set; } = false;
        public List<string> Warnings { get; set; } = new();
        public string Avatar { get; set; } = "https://api.dicebear.com/7.x/avataaars/svg?seed=PUP";
        public List<string> SavedPosts { get; set; } = new();
    }

    public class LostFoundItem
    {
        public string Id { get; set; } = "item_" + Guid.NewGuid().ToString("N")[..8];
        [Required] public string Type { get; set; } = "found"; // "lost" or "found"
        [Required(ErrorMessage = "Item Name is required.")] public string Title { get; set; } = string.Empty;
        [Required(ErrorMessage = "Category is required.")] public string Category { get; set; } = "Others";
        [Required(ErrorMessage = "Identifying features / description is required.")] public string Description { get; set; } = string.Empty;
        [Required(ErrorMessage = "Identifying features are required.")] public string IdentifyingFeatures { get; set; } = string.Empty;
        [Required(ErrorMessage = "Date is required.")] public string Date { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
        [Required(ErrorMessage = "Time is required.")] public string Time { get; set; } = DateTime.Now.ToString("HH:mm");
        public string Campus { get; set; } = "PUP Sta. Mesa (Main Campus)";
        [Required(ErrorMessage = "Location Last Seen/Found is required.")] public string Location { get; set; } = "Main Building";
        public string SpecificSpot { get; set; } = string.Empty;
        public string CurrentCustody { get; set; } = "With Poster";
        public string SecretDetail { get; set; } = string.Empty;
        public bool BlurSensitive { get; set; } = false;
        public string Status { get; set; } = "Found"; // Lost, Found, Pending Claim, Reunited
        public string ModerationStatus { get; set; } = "Active"; // Active, Pending Verification, Flagged, Archived
        public string FlagReason { get; set; } = string.Empty;
        public bool IsHidden { get; set; } = false;
        public string Image { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class ClaimRequest
    {
        public string Id { get; set; } = "claim_" + Guid.NewGuid().ToString("N")[..8];
        public string ItemId { get; set; } = string.Empty;
        public string ClaimantId { get; set; } = string.Empty;
        public string FinderId { get; set; } = string.Empty;
        public string ConversationId { get; set; } = string.Empty;
        [Required] public string Explanation { get; set; } = string.Empty;
        [Required] public string UniqueDetails { get; set; } = string.Empty;
        [Required] public string LostDateLocation { get; set; } = string.Empty;
        public string SubmittedPupIdNumber { get; set; } = string.Empty;
        public string SubmittedPupIdName { get; set; } = string.Empty;
        public string SubmittedPupIdPhoto { get; set; } = string.Empty;
        public bool IdVerifiedMatch { get; set; } = false;
        public bool IsDisputed { get; set; } = false;
        public string DisputeReason { get; set; } = string.Empty;
        public string Status { get; set; } = "Pending"; // Pending, Approved, Rejected, Disputed
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class ChatMessage
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
        public string SenderId { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public bool IsSystemMessage { get; set; } = false;
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    }

    public class Conversation
    {
        public string Id { get; set; } = "conv_" + Guid.NewGuid().ToString("N")[..8];
        public List<string> Participants { get; set; } = new();
        public string ItemId { get; set; } = string.Empty;
        public string InitiatorId { get; set; } = string.Empty;
        public string HandoverStatus { get; set; } = "Awaiting ID Check"; // Awaiting ID Check, Verified, Completed
        public List<string> UnreadByUserIds { get; set; } = new();
        public string SubmittedPupIdNumber { get; set; } = string.Empty;
        public string SubmittedPupIdName { get; set; } = string.Empty;
        public string SubmittedPupIdPhoto { get; set; } = string.Empty;
        public bool IdConfirmedByPoster { get; set; } = false;
        public bool IsDisputed { get; set; } = false;
        public List<ChatMessage> Messages { get; set; } = new();
    }

    public class DashboardViewModel
    {
        public StudentUser? CurrentUser { get; set; }
        public List<LostFoundItem> Items { get; set; } = new();
        public List<ClaimRequest> Claims { get; set; } = new();
        public List<Conversation> Conversations { get; set; } = new();
        public string ActiveTab { get; set; } = "found"; // "lost", "found", "all"
        public string SearchQuery { get; set; } = string.Empty;
        public string CategoryFilter { get; set; } = "all";
        public string LocationFilter { get; set; } = "all";
        public string DateFilter { get; set; } = string.Empty;
        public int UnreadMessagesCount { get; set; } = 0;
        public bool AzureAdConfigured { get; set; } = false;
    }

    public class CreatePostViewModel
    {
        public StudentUser? CurrentUser { get; set; }
        public LostFoundItem Item { get; set; } = new();
        public int UnreadMessagesCount { get; set; } = 0;
    }

    public class MessagesViewModel
    {
        public StudentUser CurrentUser { get; set; } = new();
        public List<Conversation> Conversations { get; set; } = new();
        public Conversation? ActiveConversation { get; set; }
        public LostFoundItem? ActiveItem { get; set; }
        public StudentUser? OtherParticipant { get; set; }
        public StudentUser? ClaimantUser { get; set; }
        public int UnreadMessagesCount { get; set; } = 0;
    }

    public class ProfileViewModel
    {
        public StudentUser CurrentUser { get; set; } = new();
        public List<LostFoundItem> ActivePosts { get; set; } = new();
        public List<ClaimRequest> ClaimHistory { get; set; } = new();
        public List<LostFoundItem> ResolvedHandovers { get; set; } = new();
        public int TotalClaimedItems { get; set; }
        public int TotalFoundItems { get; set; }
        public string ActiveSubTab { get; set; } = "posts"; // "posts", "claims", "resolved"
        public int UnreadMessagesCount { get; set; } = 0;
    }

    public class AdminDashboardViewModel
    {
        public StudentUser CurrentUser { get; set; } = new();
        public List<LostFoundItem> AllItems { get; set; } = new();
        public string StatusFilter { get; set; } = "all";
        public int ActivePostsCount { get; set; }
        public int PendingClaimsCount { get; set; }
        public int FlaggedReportsCount { get; set; }
        public int ReunitedItemsCount { get; set; }
        public int UnreadMessagesCount { get; set; } = 0;
    }

    public class AdminAuditViewModel
    {
        public StudentUser CurrentUser { get; set; } = new();
        public List<ClaimRequest> Claims { get; set; } = new();
        public List<Conversation> HandoverChats { get; set; } = new();
        public List<StudentUser> Users { get; set; } = new();
        public int UnreadMessagesCount { get; set; } = 0;
    }
}
