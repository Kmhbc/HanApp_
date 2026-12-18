using IskoFind.Controllers;
using IskoFind.Models;
using IskoFind.Models.Entities;
using IskoFind.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using ClaimEntity = IskoFind.Models.Entities.Claim;

namespace IskoFind.Tests;

[TestFixture]
public class FunctionalTestCases
{
    private static HomeController CreateHomeController(TestEnvironment env) =>
        new(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            env.WebHostEnvironment,
            env.Configuration,
            NullLogger<HomeController>.Instance);

    [Test]
    public async Task TC01_Login_ValidUser_Succeeds()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync(
            "student.valid@iskolarngbayan.pup.edu.ph",
            "Valid Student",
            studentNumber: "2023-10001-MN-0",
            emailConfirmed: true,
            password: "ValidPassword123!");

        var controller = CreateHomeController(env);
        var auth = TestEnvironment.AttachHttpContext(controller, null);

        var result = await controller.Login("student.valid@iskolarngbayan.pup.edu.ph", "ValidPassword123!");
        var redirect = result as RedirectToActionResult;

        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect!.ActionName, Is.EqualTo("Index"));
        Assert.That(auth.SignInCount, Is.EqualTo(1));
        Assert.That(controller.HttpContext.Session.GetString(PupAuthHelper.SessionKeyUserId), Is.EqualTo(user.Id));
        Assert.That(controller.TempData["ToastSuccess"]?.ToString(), Does.Contain("Valid Student"));
    }

    [Test]
    public async Task TC02_Login_InvalidCredentials_ReturnsInvalidCredentialsError()
    {
        using var env = new TestEnvironment();
        await env.CreateUserAsync(
            "student.wrongpw@iskolarngbayan.pup.edu.ph",
            "Student User",
            studentNumber: "2023-10002-MN-0",
            emailConfirmed: true,
            password: "CorrectPassword123!");

        var controller = CreateHomeController(env);
        var auth = TestEnvironment.AttachHttpContext(controller, null);

        var result = await controller.Login("student.wrongpw@iskolarngbayan.pup.edu.ph", "WrongPassword!");
        var redirect = result as RedirectToActionResult;

        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect!.ActionName, Is.EqualTo("Index"));
        Assert.That(auth.SignInCount, Is.EqualTo(0));
        Assert.That(controller.TempData["LoginError"]?.ToString(), Does.Contain("Invalid credentials"));
        Assert.That(controller.TempData["ToastError"]?.ToString(), Does.Contain("Invalid credentials"));
    }

    [Test]
    public async Task TC03_ReportLostItem_PublishesToFeedWithLostStatus()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("loser@iskolarngbayan.pup.edu.ph", "Lost Reporter");
        var controller = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(controller, user);

        var vm = new CreatePostViewModel
        {
            Date = "2026-12-18",
            Time = "14:30",
            Item = new Item
            {
                ItemType = "lost",
                Title = "Black Leather Wallet",
                Category = "Others",
                Location = "Main Building",
                IdentifyingFeatures = "Has PUP student ID inside",
                Description = "Left near the 3rd floor hallway"
            }
        };

        var result = await controller.Create(vm, photoFile: null);
        var redirect = result as RedirectToActionResult;

        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect!.ActionName, Is.EqualTo("Index"));
        Assert.That(redirect.RouteValues?["tab"], Is.EqualTo("lost"));

        var saved = await env.DbContext.Items.SingleAsync();
        Assert.That(saved.ItemType, Is.EqualTo("lost"));
        Assert.That(saved.Status, Is.EqualTo("Lost"));
        Assert.That(saved.ModerationStatus, Is.EqualTo("Active"));
        Assert.That(saved.IsHidden, Is.False);
    }

    [Test]
    public async Task TC04_ReportFoundItem_PublishesToFeedWithFoundStatus()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("finder@iskolarngbayan.pup.edu.ph", "Found Reporter");
        var controller = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(controller, user);

        var vm = new CreatePostViewModel
        {
            Date = "2026-12-18",
            Time = "09:15",
            Item = new Item
            {
                ItemType = "found",
                Title = "Blue Aquaflask Tumbler",
                Category = "Tumblers/Personal",
                Location = "Lagoon",
                IdentifyingFeatures = "Starbucks sticker on lid",
                Description = "Found on a bench near the Lagoon"
            }
        };

        var result = await controller.Create(vm, photoFile: null);
        var redirect = result as RedirectToActionResult;

        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect!.ActionName, Is.EqualTo("Index"));
        Assert.That(redirect.RouteValues?["tab"], Is.EqualTo("found"));

        var saved = await env.DbContext.Items.SingleAsync();
        Assert.That(saved.ItemType, Is.EqualTo("found"));
        Assert.That(saved.Status, Is.EqualTo("Found"));
        Assert.That(saved.ModerationStatus, Is.EqualTo("Active"));
    }

    [Test]
    public async Task TC05_ReportItem_IncompleteRequiredFields_ShowsValidationErrorsAndPreventsSubmission()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("incomplete@iskolarngbayan.pup.edu.ph", "Incomplete Reporter");
        var controller = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(controller, user);

        var vm = new CreatePostViewModel
        {
            Date = "",
            Time = "",
            Item = new Item
            {
                ItemType = "lost",
                Title = "",
                Category = "",
                Location = "",
                IdentifyingFeatures = ""
            }
        };

        var result = await controller.Create(vm, photoFile: null);
        var view = result as ViewResult;

        Assert.That(view, Is.Not.Null);
        Assert.That(controller.ModelState.IsValid, Is.False);
        Assert.That(controller.ModelState.ContainsKey("Item.Title"), Is.True);
        Assert.That(controller.ModelState.ContainsKey("Item.Category"), Is.True);
        Assert.That(controller.ModelState.ContainsKey("Item.Location"), Is.True);
        Assert.That(controller.ModelState.ContainsKey("Date"), Is.True);
        Assert.That(controller.ModelState.ContainsKey("Time"), Is.True);
        Assert.That(controller.ModelState.ContainsKey("Item.IdentifyingFeatures"), Is.True);
        Assert.That(await env.DbContext.Items.CountAsync(), Is.EqualTo(0));
    }

    [Test]
    public async Task TC06_UploadItemImage_PersistsAndAttachesImageToItemReport()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("uploader@iskolarngbayan.pup.edu.ph", "Image Uploader");
        var controller = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(controller, user);

        var photo = TestEnvironment.CreateFormFile("wallet.png", "image/png", TestEnvironment.CreateValidPngBytes(20, 20));
        var vm = new CreatePostViewModel
        {
            Date = "2026-12-18",
            Time = "10:00",
            Item = new Item
            {
                ItemType = "found",
                Title = "Casio Calculator",
                Category = "Electronics",
                Location = "CEA",
                IdentifyingFeatures = "Engraved initials on cover"
            }
        };

        var result = await controller.Create(vm, photo);
        Assert.That(result, Is.InstanceOf<RedirectToActionResult>());

        var item = await env.DbContext.Items.Include(i => i.Images).SingleAsync();
        Assert.That(item.Images, Has.Count.EqualTo(1));
        var imgPath = item.Images.Single().ImagePath;
        Assert.That(imgPath, Does.StartWith("/uploads/items/"));

        var diskPath = Path.Combine(env.WebHostEnvironment.WebRootPath, imgPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        Assert.That(File.Exists(diskPath), Is.True);
    }

    [Test]
    public async Task TC07_SearchItems_ReturnsMatchingItems()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("searcher@iskolarngbayan.pup.edu.ph", "Searcher");
        env.DbContext.Items.AddRange(
            new Item
            {
                UserId = user.Id,
                ItemType = "lost",
                Title = "Scientific Calculator",
                Category = "Electronics",
                Description = "Casio fx-991ES",
                IdentifyingFeatures = "Yellow sticker",
                Location = "CEA",
                DateOccurred = DateTime.UtcNow,
                Status = "Lost",
                ModerationStatus = "Active"
            },
            new Item
            {
                UserId = user.Id,
                ItemType = "found",
                Title = "Maroon Umbrella",
                Category = "Tumblers/Personal",
                Description = "Folding umbrella",
                IdentifyingFeatures = "Wooden handle",
                Location = "Main Building",
                DateOccurred = DateTime.UtcNow,
                Status = "Found",
                ModerationStatus = "Active"
            });
        await env.DbContext.SaveChangesAsync();

        var controller = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(controller, user);

        var view = (await controller.Index(search: "Calculator")) as ViewResult;
        var vm = view?.Model as DashboardViewModel;

        Assert.That(vm, Is.Not.Null);
        Assert.That(vm!.Items, Has.Count.EqualTo(1));
        Assert.That(vm.Items[0].Title, Is.EqualTo("Scientific Calculator"));
    }

    [Test]
    public async Task TC08_FilterItems_ByCategoryAndLocation_ReturnsMatchingItems()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("filterer@iskolarngbayan.pup.edu.ph", "Filterer");
        env.DbContext.Items.AddRange(
            new Item
            {
                UserId = user.Id,
                ItemType = "lost",
                Title = "Flash Drive",
                Category = "Electronics",
                Description = "SanDisk 32GB",
                IdentifyingFeatures = "Red cap",
                Location = "CEA",
                DateOccurred = DateTime.UtcNow,
                Status = "Lost",
                ModerationStatus = "Active"
            },
            new Item
            {
                UserId = user.Id,
                ItemType = "found",
                Title = "Powerbank",
                Category = "Electronics",
                Description = "Romoss 10000mAh",
                IdentifyingFeatures = "White casing",
                Location = "Main Building",
                DateOccurred = DateTime.UtcNow,
                Status = "Found",
                ModerationStatus = "Active"
            },
            new Item
            {
                UserId = user.Id,
                ItemType = "lost",
                Title = "Calculus Book",
                Category = "Books/Documents",
                Description = "Hardcover textbook",
                IdentifyingFeatures = "Name on inside cover",
                Location = "CEA",
                DateOccurred = DateTime.UtcNow,
                Status = "Lost",
                ModerationStatus = "Active"
            });
        await env.DbContext.SaveChangesAsync();

        var controller = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(controller, user);

        var view = (await controller.Index(category: "Electronics", location: "CEA")) as ViewResult;
        var vm = view?.Model as DashboardViewModel;

        Assert.That(vm, Is.Not.Null);
        Assert.That(vm!.Items, Has.Count.EqualTo(1));
        Assert.That(vm.Items[0].Title, Is.EqualTo("Flash Drive"));
    }

    [Test]
    public async Task TC09_SaveToFavorites_AddsItemToUsersFavoritesList()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("favuser@iskolarngbayan.pup.edu.ph", "Fav User");
        var item = new Item
        {
            UserId = user.Id,
            ItemType = "found",
            Title = "PUP Lanyard",
            Category = "IDs/Cards",
            Description = "Maroon lanyard",
            IdentifyingFeatures = "Gold clasp",
            Location = "Main Building",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        var controller = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(controller, user);

        await controller.ToggleBookmark(item.ItemId);
        Assert.That(await env.DbContext.Favorites.CountAsync(f => f.UserId == user.Id && f.ItemId == item.ItemId), Is.EqualTo(1));

        var favView = (await controller.Favorites()) as ViewResult;
        var favVm = favView?.Model as DashboardViewModel;
        Assert.That(favVm, Is.Not.Null);
        Assert.That(favVm!.Items.Select(i => i.ItemId), Contains.Item(item.ItemId));
    }

    [Test]
    public async Task TC10_SendPrivateMessage_AppendsMessageToConversation()
    {
        using var env = new TestEnvironment();
        var finder = await env.CreateUserAsync("msgfinder@iskolarngbayan.pup.edu.ph", "Finder");
        var claimant = await env.CreateUserAsync("msgclaimant@iskolarngbayan.pup.edu.ph", "Claimant");

        var item = new Item
        {
            UserId = finder.Id,
            ItemType = "found",
            Title = "Earphones",
            Category = "Electronics",
            Description = "White wired earphones",
            IdentifyingFeatures = "Taped jack",
            Location = "South Wing",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        var msgCtrl = new MessagesController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(msgCtrl, claimant);
        await msgCtrl.StartThread(item.ItemId);

        var conv = await env.DbContext.Conversations.SingleAsync();
        await msgCtrl.Send(conv.ConversationId, "Hello, I can describe the scratch on the case.");

        var sent = await env.DbContext.Messages
            .Where(m => m.ConversationId == conv.ConversationId && !m.IsSystemMessage)
            .SingleAsync();
        Assert.That(sent.SenderId, Is.EqualTo(claimant.Id));
        Assert.That(sent.MessageContent, Is.EqualTo("Hello, I can describe the scratch on the case."));
    }

    [Test]
    public async Task TC11_StartItemClaim_CreatesClaimConversationAndSetsPendingClaimStatus()
    {
        using var env = new TestEnvironment();
        var finder = await env.CreateUserAsync("claimfinder@iskolarngbayan.pup.edu.ph", "Finder");
        var claimant = await env.CreateUserAsync("claimant11@iskolarngbayan.pup.edu.ph", "Claimant");

        var item = new Item
        {
            UserId = finder.Id,
            ItemType = "found",
            Title = "Lost Glasses",
            Category = "Tumblers/Personal",
            Description = "Black framed glasses",
            IdentifyingFeatures = "Blue case",
            Location = "Ninoy Aquino Library",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        var msgCtrl = new MessagesController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(msgCtrl, claimant);

        var res = await msgCtrl.StartThread(item.ItemId);
        Assert.That(res, Is.InstanceOf<RedirectToActionResult>());

        await env.DbContext.Entry(item).ReloadAsync();
        Assert.That(item.Status, Is.EqualTo("Pending Claim"));
        Assert.That(item.ModerationStatus, Is.EqualTo("Pending Verification"));

        var conv = await env.DbContext.Conversations.Include(c => c.Participants).SingleAsync();
        Assert.That(conv.Participants, Has.Count.EqualTo(2));
        var claim = await env.DbContext.Claims.SingleAsync();
        Assert.That(claim.ClaimantId, Is.EqualTo(claimant.Id));
        Assert.That(claim.FinderId, Is.EqualTo(finder.Id));
    }

    [Test]
    public async Task TC12_SubmitPupIdVerification_AcceptsSubmittedIdentificationDetails()
    {
        using var env = new TestEnvironment();
        var finder = await env.CreateUserAsync("idfinder@iskolarngbayan.pup.edu.ph", "Finder");
        var claimant = await env.CreateUserAsync("idclaimant@iskolarngbayan.pup.edu.ph", "Juan Claimant");

        var item = new Item
        {
            UserId = finder.Id,
            ItemType = "found",
            Title = "Student Notebook",
            Category = "Books/Documents",
            Description = "Spiral notebook",
            IdentifyingFeatures = "Math notes",
            Location = "Main Building",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        var msgCtrl = new MessagesController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(msgCtrl, claimant);
        await msgCtrl.StartThread(item.ItemId);

        var conv = await env.DbContext.Conversations.SingleAsync();
        var proof = TestEnvironment.CreateFormFile("pup_id.png", "image/png", TestEnvironment.CreateValidPngBytes());
        await msgCtrl.SubmitIdVerification(conv.ConversationId, "2023-00123-MN-0", "Juan Claimant", proof);

        var claim = await env.DbContext.Claims.SingleAsync();
        Assert.That(claim.SubmittedPupIdNumber, Is.EqualTo("2023-00123-MN-0"));
        Assert.That(claim.SubmittedPupIdName, Is.EqualTo("Juan Claimant"));
        Assert.That(claim.ProofImagePath, Does.StartWith(FileUploadHelper.PrivateClaimPrefix));
    }

    [Test]
    public async Task TC13_CompleteItemHandover_UpdatesStatusToReunited_AndExcludesFromActiveFeed()
    {
        using var env = new TestEnvironment();
        var finder = await env.CreateUserAsync("handover.finder@iskolarngbayan.pup.edu.ph", "Finder");
        var claimant = await env.CreateUserAsync("handover.claimant@iskolarngbayan.pup.edu.ph", "Claimant");

        var item = new Item
        {
            UserId = finder.Id,
            ItemType = "found",
            Title = "Laptop Charger",
            Category = "Electronics",
            Description = "65W USB-C charger",
            IdentifyingFeatures = "White velcro strap",
            Location = "CEA",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        var msgCtrl = new MessagesController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(msgCtrl, claimant);
        await msgCtrl.StartThread(item.ItemId);
        var conv = await env.DbContext.Conversations.SingleAsync();

        var proof = TestEnvironment.CreateFormFile("id.png", "image/png", TestEnvironment.CreateValidPngBytes());
        await msgCtrl.SubmitIdVerification(conv.ConversationId, "2023-00555-MN-0", "Claimant", proof);

        TestEnvironment.AttachHttpContext(msgCtrl, finder);
        await msgCtrl.VerifyHandover(conv.ConversationId, "Verified");

        TestEnvironment.AttachHttpContext(msgCtrl, claimant);
        await msgCtrl.VerifyHandover(conv.ConversationId, "Completed");

        await env.DbContext.Entry(item).ReloadAsync();
        Assert.That(item.Status, Is.EqualTo("Reunited"));
        Assert.That(item.ModerationStatus, Is.EqualTo("Archived"));

        var homeCtrl = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(homeCtrl, null);
        var feedView = (await homeCtrl.Index()) as ViewResult;
        var feedVm = feedView?.Model as DashboardViewModel;

        Assert.That(feedVm, Is.Not.Null);
        Assert.That(feedVm!.Items.Any(i => i.ItemId == item.ItemId), Is.False);
        Assert.That(feedVm.ReunitedItemsCount, Is.EqualTo(1));
    }

    [Test]
    public async Task TC14_ReportSuspiciousPost_FlagsItemForModeratorReview()
    {
        using var env = new TestEnvironment();
        var poster = await env.CreateUserAsync("poster14@iskolarngbayan.pup.edu.ph", "Poster");
        var reporter = await env.CreateUserAsync("reporter14@iskolarngbayan.pup.edu.ph", "Reporter");

        var item = new Item
        {
            UserId = poster.Id,
            ItemType = "found",
            Title = "Suspicious Listing",
            Category = "Others",
            Description = "Asking for reward money",
            IdentifyingFeatures = "None",
            Location = "Main Building",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        var homeCtrl = CreateHomeController(env);
        TestEnvironment.AttachHttpContext(homeCtrl, reporter);

        await homeCtrl.FlagItem(item.ItemId, "Asking for money", "Demanding cash reward");

        await env.DbContext.Entry(item).ReloadAsync();
        Assert.That(item.ModerationStatus, Is.EqualTo("Flagged"));
        Assert.That(item.FlagReason, Is.EqualTo("Asking for money"));

        var report = await env.DbContext.Reports.SingleAsync();
        Assert.That(report.ItemId, Is.EqualTo(item.ItemId));
        Assert.That(report.ReporterId, Is.EqualTo(reporter.Id));
        Assert.That(report.Status, Is.EqualTo("Pending"));
    }

    [Test]
    public async Task TC15_AccessUserProfile_ReturnsActivePostsClaimHistoryAndResolvedHandovers()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("profile.user@iskolarngbayan.pup.edu.ph", "Profile User");
        var other = await env.CreateUserAsync("other.user@iskolarngbayan.pup.edu.ph", "Other User");

        var activeItem = new Item
        {
            UserId = user.Id,
            ItemType = "lost",
            Title = "Active Lost Pen",
            Category = "Others",
            Description = "Black pen",
            IdentifyingFeatures = "Silver clip",
            Location = "Main Building",
            DateOccurred = DateTime.UtcNow,
            Status = "Lost",
            ModerationStatus = "Active"
        };
        var reunitedItem = new Item
        {
            UserId = user.Id,
            ItemType = "found",
            Title = "Resolved Tumbler",
            Category = "Tumblers/Personal",
            Description = "Green tumbler",
            IdentifyingFeatures = "Sticker",
            Location = "Lagoon",
            DateOccurred = DateTime.UtcNow,
            Status = "Reunited",
            ModerationStatus = "Archived"
        };
        env.DbContext.Items.AddRange(activeItem, reunitedItem);
        await env.DbContext.SaveChangesAsync();

        env.DbContext.Claims.Add(new ClaimEntity
        {
            ItemId = reunitedItem.ItemId,
            ClaimantId = other.Id,
            FinderId = user.Id,
            Explanation = "Mine",
            UniqueDetails = "Sticker",
            LostDateLocation = "Lagoon",
            Status = "Approved"
        });
        await env.DbContext.SaveChangesAsync();

        var profileCtrl = new ProfileController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(profileCtrl, user);

        var view = (await profileCtrl.Index()) as ViewResult;
        var vm = view?.Model as ProfileViewModel;

        Assert.That(vm, Is.Not.Null);
        Assert.That(vm!.ActivePosts, Has.Count.EqualTo(1));
        Assert.That(vm.ActivePosts[0].Title, Is.EqualTo("Active Lost Pen"));
        Assert.That(vm.ResolvedHandovers, Has.Count.EqualTo(1));
        Assert.That(vm.ResolvedHandovers[0].Title, Is.EqualTo("Resolved Tumbler"));
        Assert.That(vm.ClaimHistory, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TC16_AdminDashboard_AsModerator_AllowsAccess()
    {
        using var env = new TestEnvironment();
        var admin = await env.CreateUserAsync(
            SeedDataHelper.PrimaryAdminEmail,
            "OSAS Admin",
            isAdmin: true);

        var adminCtrl = new AdminController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(adminCtrl, admin, isAdmin: true);

        var result = await adminCtrl.Index();
        var view = result as ViewResult;

        Assert.That(view, Is.Not.Null);
        Assert.That(view!.Model, Is.InstanceOf<AdminDashboardViewModel>());
    }

    [Test]
    public async Task TC17_AdminDashboard_WithoutModeratorPrivileges_DeniesAccess()
    {
        using var env = new TestEnvironment();
        var student = await env.CreateUserAsync(
            SeedDataHelper.SecondaryStandardEmail,
            "Juan Dela Cruz (Test Claimant)",
            studentNumber: "2023-00002-MN-0",
            isAdmin: false);

        var adminCtrl = new AdminController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(adminCtrl, student, isAdmin: false);

        var result = await adminCtrl.Index();
        var redirect = result as RedirectToActionResult;

        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect!.ActionName, Is.EqualTo("Index"));
        Assert.That(redirect.ControllerName, Is.EqualTo("Home"));
    }

    [Test]
    public async Task TC18_RejectOwnershipClaimAsModerator_SetsRejectedAndReopensItem()
    {
        using var env = new TestEnvironment();
        var admin = await env.CreateUserAsync("mod18@iskolarngbayan.pup.edu.ph", "Moderator", isAdmin: true);
        var finder = await env.CreateUserAsync("finder18@iskolarngbayan.pup.edu.ph", "Finder");
        var claimant = await env.CreateUserAsync("claimant18@iskolarngbayan.pup.edu.ph", "Claimant");

        var item = new Item
        {
            UserId = finder.Id,
            ItemType = "found",
            Title = "Smartwatch",
            Category = "Electronics",
            Description = "Black smartwatch",
            IdentifyingFeatures = "Cracked corner",
            Location = "CEA",
            DateOccurred = DateTime.UtcNow,
            Status = "Pending Claim",
            ModerationStatus = "Pending Verification"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        var claim = new ClaimEntity
        {
            ItemId = item.ItemId,
            ClaimantId = claimant.Id,
            FinderId = finder.Id,
            Explanation = "Mine",
            UniqueDetails = "Cracked corner",
            LostDateLocation = "CEA",
            Status = "Disputed",
            IsDisputed = true
        };
        env.DbContext.Claims.Add(claim);
        await env.DbContext.SaveChangesAsync();

        var adminCtrl = new AdminController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(adminCtrl, admin, isAdmin: true);

        await adminCtrl.ResolveClaim(claim.ClaimId, "Reject");

        await env.DbContext.Entry(claim).ReloadAsync();
        await env.DbContext.Entry(item).ReloadAsync();
        Assert.That(claim.Status, Is.EqualTo("Rejected"));
        Assert.That(item.Status, Is.EqualTo("Found"));
        Assert.That(item.ModerationStatus, Is.EqualTo("Active"));
    }

    [Test]
    public async Task TC19_Logout_SignsUserOutAndRedirectsToLandingPage()
    {
        using var env = new TestEnvironment();
        var user = await env.CreateUserAsync("logout@iskolarngbayan.pup.edu.ph", "Logout User");

        var homeCtrl = CreateHomeController(env);
        var auth = TestEnvironment.AttachHttpContext(homeCtrl, user);
        homeCtrl.HttpContext.Session.SetString(PupAuthHelper.SessionKeyUserId, user.Id);

        var result = await homeCtrl.Logout();
        var redirect = result as RedirectToActionResult;

        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect!.ActionName, Is.EqualTo("Index"));
        Assert.That(auth.SignOutCount, Is.EqualTo(1));
        Assert.That(homeCtrl.HttpContext.Session.GetString(PupAuthHelper.SessionKeyUserId), Is.Null);
    }

    [Test]
    public async Task MessagesController_StartThread_RollsBackTransaction_WhenMidTransactionSaveFails()
    {
        var interceptor = new FailOnNthSaveChangesInterceptor(failOnCallNumber: 2);
        using var env = new TestEnvironment(interceptor);

        var finder = await env.CreateUserAsync("tx.finder@iskolarngbayan.pup.edu.ph", "Finder");
        var claimant = await env.CreateUserAsync("tx.claimant@iskolarngbayan.pup.edu.ph", "Claimant");

        var item = new Item
        {
            UserId = finder.Id,
            ItemType = "found",
            Title = "Rollback Test Item",
            Category = "Others",
            Description = "Test item",
            IdentifyingFeatures = "Tag",
            Location = "Main Building",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        // Arm the interceptor right before StartThread (1st SaveChanges inside StartThread saves Conversation, 2nd saves Claim/Item update)
        interceptor.ResetAndArm(failOnCallNumber: 2);

        var msgCtrl = new MessagesController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(msgCtrl, claimant);

        var res = await msgCtrl.StartThread(item.ItemId);
        var redirect = res as RedirectToActionResult;

        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect!.ActionName, Is.EqualTo("Index"));
        Assert.That(redirect.ControllerName, Is.EqualTo("Home"));
        Assert.That(msgCtrl.TempData["ToastError"]?.ToString(), Is.Not.Null.And.Not.Empty);

        // Transaction must have rolled back the Conversation insert from the 1st SaveChangesAsync
        Assert.That(await env.DbContext.Conversations.CountAsync(), Is.EqualTo(0));
        Assert.That(await env.DbContext.Claims.CountAsync(), Is.EqualTo(0));
        Assert.That(await env.DbContext.Notifications.CountAsync(), Is.EqualTo(0));

        var reloadedItem = await env.DbContext.Items.AsNoTracking().SingleAsync(i => i.ItemId == item.ItemId);
        Assert.That(reloadedItem.Status, Is.EqualTo("Found"));
    }

    private sealed class FailOnNthSaveChangesInterceptor(int failOnCallNumber) : SaveChangesInterceptor
    {
        private int _callCount;
        private int _targetCall = failOnCallNumber;
        private bool _armed;

        public void ResetAndArm(int failOnCallNumber)
        {
            _callCount = 0;
            _targetCall = failOnCallNumber;
            _armed = true;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (_armed && ++_callCount == _targetCall)
            {
                _armed = false;
                throw new DbUpdateException("Simulated mid-transaction database failure.");
            }

            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
