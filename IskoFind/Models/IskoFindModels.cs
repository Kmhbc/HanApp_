using System.ComponentModel.DataAnnotations;
using IskoFind.Models.Entities;

namespace IskoFind.Models
{
    public static class IskoFindConstants
    {
        public static readonly string[] Categories =
        {
            "IDs/Cards",
            "Electronics",
            "Tumblers/Personal",
            "Bags",
            "Books/Documents",
            "Others"
        };

        public static readonly string[] DefaultPupLocations =
        {
            "Main Building",
            "Lagoon",
            "Charlie del Rosario",
            "CEA",
            "COC",
            "Hasmin",
            "Ninoy Aquino Library",
            "South Wing",
            "North Wing",
            "Grandstand / Oval"
        };
    }

    public class RegisterUserInputModel
    {
        [Required(ErrorMessage = "Full name is required.")]
        [MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Student number is required.")]
        [MaxLength(30)]
        public string StudentNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "PUP WebMail is required.")]
        [EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required.")]
        [MinLength(6, ErrorMessage = "Password must be at least 6 characters.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [MaxLength(150)]
        public string Campus { get; set; } = "PUP Sta. Mesa (Main Campus)";

        [MaxLength(150)]
        public string College { get; set; } = string.Empty;

        [MaxLength(150)]
        public string ProgramYear { get; set; } = string.Empty;
    }

    public class DashboardViewModel
    {

        public ApplicationUser? CurrentUser { get; set; }
        public List<Item> Items { get; set; } = new();
        public List<Item> RecentItems { get; set; } = new();
        public List<string> CampusLocations { get; set; } = new();
        public HashSet<int> SavedItemIds { get; set; } = new();

        public string ActiveTab { get; set; } = "found";
        public string? SearchQuery { get; set; }
        public string CategoryFilter { get; set; } = "all";
        public string LocationFilter { get; set; } = "all";
        public string? DateFilter { get; set; }

        public int ReunitedItemsCount { get; set; } = 0;
        public int FoundItemsCount { get; set; } = 0;
        public int LostItemsCount { get; set; } = 0;
        public int TotalVisibleItemsCount { get; set; } = 0;
       
        public List<Claim> Claims { get; set; } = new();
        public List<Conversation> Conversations { get; set; } = new();

        public int UnreadMessagesCount { get; set; } = 0;
        public bool AzureAdConfigured { get; set; } = false;
        public bool IsModerator { get; set; } = false;
    }

    public class CreatePostViewModel
    {
        public ApplicationUser? CurrentUser { get; set; }
        public Item Item { get; set; } = new();
        public string Date { get; set; } = DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd");
        public string Time { get; set; } = DateTime.UtcNow.AddHours(8).ToString("HH:mm");
        public List<string> CampusLocations { get; set; } = new();
        public int UnreadMessagesCount { get; set; } = 0;
        public bool IsModerator { get; set; } = false;
    }

    public class MessagesViewModel
    {
        public ApplicationUser CurrentUser { get; set; } = new();
        public List<Conversation> Conversations { get; set; } = new();
        public Conversation? ActiveConversation { get; set; }
        public Item? ActiveItem { get; set; }
        public Claim? ActiveClaim { get; set; }
        public ApplicationUser? OtherParticipant { get; set; }
        public ApplicationUser? ClaimantUser { get; set; }
        public int UnreadMessagesCount { get; set; } = 0;
        public bool IsModerator { get; set; } = false;
    }

    public class ProfileViewModel
    {
        public ApplicationUser CurrentUser { get; set; } = new();
        public List<Item> ActivePosts { get; set; } = new();
        public List<Claim> ClaimHistory { get; set; } = new();
        public List<Item> ResolvedHandovers { get; set; } = new();
        public List<UserWarning> UserWarnings { get; set; } = new();
        public int TotalClaimedItems { get; set; }
        public int TotalFoundItems { get; set; }
        public string ActiveSubTab { get; set; } = "posts"; // "posts", "claims", "resolved"
        public int UnreadMessagesCount { get; set; } = 0;
        public bool IsModerator { get; set; } = false;
    }

    public class AdminDashboardViewModel
    {
        public ApplicationUser CurrentUser { get; set; } = new();
        public List<Item> AllItems { get; set; } = new();
        public string StatusFilter { get; set; } = "all";
        public int ActivePostsCount { get; set; }
        public int PendingClaimsCount { get; set; }
        public int FlaggedReportsCount { get; set; }
        public int ReunitedItemsCount { get; set; }
        public int UnreadMessagesCount { get; set; } = 0;
        public bool IsModerator { get; set; } = true;
    }

    public class AdminAuditViewModel
    {
        public ApplicationUser CurrentUser { get; set; } = new();
        public List<Claim> Claims { get; set; } = new();
        public List<Conversation> HandoverChats { get; set; } = new();
        public List<ApplicationUser> Users { get; set; } = new();
        public List<Report> Reports { get; set; } = new();
        public int UnreadMessagesCount { get; set; } = 0;
        public bool IsModerator { get; set; } = true;
    }
}