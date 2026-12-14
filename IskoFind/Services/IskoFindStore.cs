using IskoFind.Models;

namespace IskoFind.Services
{
    public static class IskoFindStore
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

        public static readonly string[] PupLocations =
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

        private static string MakeItemSvgThumb(string bgColor, string accentColor, string label, string emoji)
        {
            var svg = $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 400 260'><rect width='400' height='260' fill='{bgColor}'/><rect x='14' y='14' width='372' height='232' rx='16' fill='none' stroke='{accentColor}' stroke-width='3' stroke-dasharray='8 6' opacity='0.55'/><text x='200' y='125' text-anchor='middle' font-size='64'>{emoji}</text><text x='200' y='195' text-anchor='middle' font-family='sans-serif' font-weight='700' font-size='18' fill='{accentColor}'>{label}</text></svg>";
            return "data:image/svg+xml;utf8," + Uri.EscapeDataString(svg);
        }

        public static List<StudentUser> Users { get; } = new()
        {
            new StudentUser
            {
                Id = "u_student1",
                FullName = "Juan Dela Cruz",
                StudentNumber = "2023-04812-MN-0",
                Email = "juandelacruz@iskolarngbayan.pup.edu.ph",
                Password = "password123",
                Campus = "PUP Sta. Mesa (Main Campus)",
                College = "College of Computer and Information Sciences (CCIS)",
                ProgramYear = "BS Information Technology - 3rd Year",
                Role = "student",
                Verified = true,
                SavedPosts = new List<string> { "item_1", "item_4" },
                Avatar = "https://api.dicebear.com/7.x/avataaars/svg?seed=JuanPUP"
            },
            new StudentUser
            {
                Id = "u_student2",
                FullName = "Maria Clara Santos",
                StudentNumber = "2022-09123-MN-0",
                Email = "mariaclara.santos@iskolarngbayan.pup.edu.ph",
                Password = "password123",
                Campus = "PUP Sta. Mesa (Main Campus)",
                College = "College of Accountancy and Finance (CAF)",
                ProgramYear = "BS Accountancy - 4th Year",
                Role = "student",
                Verified = true,
                SavedPosts = new List<string> { "item_2" },
                Avatar = "https://api.dicebear.com/7.x/avataaars/svg?seed=MariaPUP"
            },
            new StudentUser
            {
                Id = "u_student3",
                FullName = "Rafael Mendoza",
                StudentNumber = "2024-01945-MN-0",
                Email = "rafael.mendoza@iskolarngbayan.pup.edu.ph",
                Password = "password123",
                Campus = "PUP Sta. Mesa (Main Campus)",
                College = "College of Engineering (CEA)",
                ProgramYear = "BS Civil Engineering - 2nd Year",
                Role = "student",
                Verified = true,
                Warnings = new List<string> { "Reminder: Please keep item custody details accurate when posting." },
                Avatar = "https://api.dicebear.com/7.x/avataaars/svg?seed=RafaelPUP"
            },
            new StudentUser
            {
                Id = "u_admin",
                FullName = "OSAS Moderator Desk",
                StudentNumber = "ADMIN-OSAS-01",
                Email = "osas.moderator@iskolarngbayan.pup.edu.ph",
                Password = "admin123",
                Campus = "PUP Sta. Mesa (Main Campus)",
                College = "Office of the Student Affairs and Services",
                ProgramYear = "University Moderator",
                Role = "admin",
                Verified = true,
                Avatar = "https://api.dicebear.com/7.x/initials/svg?seed=OSAS&backgroundColor=7A0000"
            }
        };

        public static List<LostFoundItem> Items { get; } = new()
        {
            new LostFoundItem
            {
                Id = "item_1",
                Type = "found",
                Title = "Aquaflask 32oz Maroon Tumbler",
                Category = "Tumblers/Personal",
                Description = "Matte maroon Aquaflask 32oz with a black silicone boot and engineering stickers on the lower half.",
                IdentifyingFeatures = "Owner initials engraved on the underside of the silicone boot; PUP CEA sticker near handle.",
                Date = "2026-12-12",
                Time = "10:30",
                Campus = "PUP Sta. Mesa (Main Campus)",
                Location = "Ninoy Aquino Library",
                SpecificSpot = "3rd Floor Filipiniana Section, Table 4",
                CurrentCustody = "With Finder (Lagoon / Library Lobby meetup)",
                Status = "Found",
                ModerationStatus = "Active",
                Image = MakeItemSvgThumb("#FAF6EE", "#7A0000", "Maroon Tumbler", "🥤"),
                UserId = "u_student2",
                CreatedAt = DateTime.UtcNow.AddHours(-2)
            },
            new LostFoundItem
            {
                Id = "item_2",
                Type = "lost",
                Title = "Black Leather Bifold Wallet with Beep Card",
                Category = "Others",
                Description = "Slim black leather wallet containing a student Beep card and 2x2 ID photos.",
                IdentifyingFeatures = "Slightly worn stitching on top right corner; tiny golden PUP pin inside coin pocket.",
                Date = "2026-12-11",
                Time = "14:15",
                Campus = "PUP Sta. Mesa (Main Campus)",
                Location = "South Wing",
                SpecificSpot = "4th Floor Corridor near Room S405",
                Status = "Lost",
                ModerationStatus = "Active",
                Image = MakeItemSvgThumb("#FAF6EE", "#4D2612", "Black Leather Wallet", "👛"),
                UserId = "u_student1",
                CreatedAt = DateTime.UtcNow.AddHours(-12)
            },
            new LostFoundItem
            {
                Id = "item_3",
                Type = "found",
                Title = "PUP Student ID Card with Maroon Lanyard",
                Category = "IDs/Cards",
                Description = "Found a PUP Student ID with a maroon Iskolar lanyard near the Lagoon food stalls.",
                IdentifyingFeatures = "Has a clear acrylic card protector with a small yellow star sticker on the back.",
                Date = "2026-12-13",
                Time = "12:20",
                Campus = "PUP Sta. Mesa (Main Campus)",
                Location = "Lagoon",
                SpecificSpot = "Bench near Stall #7",
                CurrentCustody = "Surrendered to Main Building OSAS Desk",
                BlurSensitive = true,
                Status = "Pending Claim",
                ModerationStatus = "Pending Verification",
                Image = MakeItemSvgThumb("#FAF6EE", "#7A0000", "PUP Student ID", "🪪"),
                UserId = "u_student2",
                CreatedAt = DateTime.UtcNow.AddHours(-1)
            },
            new LostFoundItem
            {
                Id = "item_4",
                Type = "lost",
                Title = "Casio Scientific Calculator (fx-991ES Plus)",
                Category = "Electronics",
                Description = "Silver/black Casio scientific calculator left after an engineering quiz.",
                IdentifyingFeatures = "Name tag tape at the back with faded blue ink; small scratch above the SHIFT key.",
                Date = "2026-12-10",
                Time = "16:40",
                Campus = "PUP Sta. Mesa (Main Campus)",
                Location = "CEA",
                SpecificSpot = "Room 304 drafting tables",
                Status = "Lost",
                ModerationStatus = "Active",
                Image = MakeItemSvgThumb("#FAF6EE", "#1D120C", "Scientific Calculator", "🧮"),
                UserId = "u_student3",
                CreatedAt = DateTime.UtcNow.AddDays(-1)
            },
            new LostFoundItem
            {
                Id = "item_5",
                Type = "found",
                Title = "Canvas Tote Bag with Calculus Notebook",
                Category = "Bags",
                Description = "Cream canvas tote bag containing a spiral notebook and pencil pouch.",
                IdentifyingFeatures = "Embroidered sunflower patch on front pocket; maroon umbrella inside.",
                Date = "2026-12-09",
                Time = "15:10",
                Campus = "PUP Sta. Mesa (Main Campus)",
                Location = "Charlie del Rosario",
                SpecificSpot = "Hallway bench 2nd floor",
                Status = "Reunited",
                ModerationStatus = "Archived",
                Image = MakeItemSvgThumb("#FAF6EE", "#8C5A1E", "Canvas Tote Bag", "👜"),
                UserId = "u_student1",
                CreatedAt = DateTime.UtcNow.AddDays(-3)
            },
            new LostFoundItem
            {
                Id = "item_6",
                Type = "found",
                Title = "Suspicious Unverified MacBook Charger Bundle",
                Category = "Electronics",
                Description = "Claiming to have multiple laptops/chargers for meetup outside campus.",
                IdentifyingFeatures = "Reported by student for off-campus meetup request.",
                Date = "2026-12-12",
                Time = "18:05",
                Campus = "PUP Sta. Mesa (Main Campus)",
                Location = "COC",
                SpecificSpot = "Lobby entrance",
                Status = "Found",
                ModerationStatus = "Flagged",
                FlagReason = "Requested off-campus cash fee during handover.",
                Image = MakeItemSvgThumb("#FFF5F5", "#991B1B", "Flagged Report", "⚠️"),
                UserId = "u_student3",
                CreatedAt = DateTime.UtcNow.AddHours(-5)
            }
        };

        public static List<ClaimRequest> Claims { get; } = new()
        {
            new ClaimRequest
            {
                Id = "claim_1",
                ItemId = "item_3",
                ClaimantId = "u_student1",
                FinderId = "u_student2",
                ConversationId = "conv_1",
                Explanation = "My PUP Student ID slipped out of my bag while buying lunch at the Lagoon.",
                UniqueDetails = "Yellow star sticker at the lower-left corner of the acrylic holder.",
                LostDateLocation = "2026-12-13 at Lagoon Stall #7",
                SubmittedPupIdNumber = "2023-04812-MN-0",
                SubmittedPupIdName = "Juan Dela Cruz",
                IdVerifiedMatch = false,
                IsDisputed = true,
                DisputeReason = "Awaiting moderator audit to confirm acrylic sticker & student ID number.",
                Status = "Pending",
                CreatedAt = DateTime.UtcNow.AddMinutes(-45)
            }
        };

        public static List<Conversation> Conversations { get; } = new()
        {
            new Conversation
            {
                Id = "conv_1",
                ItemId = "item_3",
                InitiatorId = "u_student1",
                Participants = new List<string> { "u_student1", "u_student2" },
                HandoverStatus = "Awaiting ID Check",
                UnreadByUserIds = new List<string> { "u_student1" },
                SubmittedPupIdNumber = "2023-04812-MN-0",
                SubmittedPupIdName = "Juan Dela Cruz",
                Messages = new List<ChatMessage>
                {
                    new ChatMessage
                    {
                        SenderId = "system",
                        IsSystemMessage = true,
                        Text = "Claim thread opened for 'PUP Student ID Card with Maroon Lanyard' (Lagoon). Please verify official PUP ID before campus handover.",
                        Timestamp = DateTime.UtcNow.AddMinutes(-45)
                    },
                    new ChatMessage
                    {
                        SenderId = "u_student1",
                        Text = "Hi Maria! I believe that's my PUP ID. It has a small yellow star sticker on the back of the clear protector.",
                        Timestamp = DateTime.UtcNow.AddMinutes(-38)
                    },
                    new ChatMessage
                    {
                        SenderId = "u_student2",
                        Text = "Hello Juan! Yes, I see the star sticker! Please submit your PUP ID verification in the chat so we can mark it verified and meet at the Main Building OSAS desk.",
                        Timestamp = DateTime.UtcNow.AddMinutes(-20)
                    }
                }
            }
        };

        public static int GetUnreadCount(string? userId)
        {
            if (string.IsNullOrEmpty(userId)) return 0;
            return Conversations.Count(c => c.Participants.Contains(userId) && c.UnreadByUserIds.Contains(userId));
        }

        public static string NormalizeType(string? rawType)
        {
            if (string.Equals(rawType, "missing", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rawType, "lost", StringComparison.OrdinalIgnoreCase))
            {
                return "lost";
            }
            return "found";
        }
    }
}
