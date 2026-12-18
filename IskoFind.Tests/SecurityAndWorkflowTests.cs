using System.Text;
using IskoFind.Controllers;
using IskoFind.Models;
using IskoFind.Models.Entities;
using IskoFind.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using ClaimEntity = IskoFind.Models.Entities.Claim;

namespace IskoFind.Tests;

[TestFixture]
public class SecurityAndWorkflowTests
{
    [Test]
    public async Task FileUploadHelper_RejectsSpoofedAndMalformedImages_AcceptsAndReencodesValidPng()
    {
        // 1. Spoofed HTML disguised as .jpg
        var htmlBytes = Encoding.UTF8.GetBytes("<html><script>alert(1)</script></html>");
        var spoofed = TestEnvironment.CreateFormFile("evil.jpg", "image/jpeg", htmlBytes);
        var (spoofOk, spoofErr, _) = await FileUploadHelper.ValidateImageAsync(spoofed);
        Assert.That(spoofOk, Is.False);
        Assert.That(spoofErr, Is.Not.Null);

        // 2. Valid PNG magic bytes followed by corrupted/malformed body
        var malformedPngBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0xFF, 0xFF };
        var malformedPng = TestEnvironment.CreateFormFile("corrupt.png", "image/png", malformedPngBytes);
        var (malformedOk, malformedErr, _) = await FileUploadHelper.ValidateImageAsync(malformedPng);
        Assert.That(malformedOk, Is.False);
        Assert.That(malformedErr, Is.Not.Null);

        // 3. Real decodable PNG with EXIF metadata
        var validPngBytes = TestEnvironment.CreateValidPngBytes(16, 16, withExif: true);
        var validPng = TestEnvironment.CreateFormFile("id.png", "image/png", validPngBytes);
        var (pngOk, pngErr, ext) = await FileUploadHelper.ValidateImageAsync(validPng);
        Assert.That(pngOk, Is.True);
        Assert.That(pngErr, Is.Null);
        Assert.That(ext, Is.EqualTo(".png"));
    }

    [Test]
    public async Task FileUploadHelper_StoresReencodedClaimProofOutsideWebRoot_StripsMetadata_AndBlocksTraversal()
    {
        using var env = new TestEnvironment();
        var validPngBytes = TestEnvironment.CreateValidPngBytes(16, 16, withExif: true);
        var validPng = TestEnvironment.CreateFormFile("id.png", "image/png", validPngBytes);

        var stored = await FileUploadHelper.SavePrivateClaimProofAsync(env.WebHostEnvironment, validPng, ".png");
        Assert.That(stored, Does.StartWith(FileUploadHelper.PrivateClaimPrefix));

        var (resolvedPath, contentType) = FileUploadHelper.ResolveClaimProofFile(env.WebHostEnvironment, stored);
        Assert.That(resolvedPath, Is.Not.Null);
        Assert.That(contentType, Is.EqualTo("image/png"));
        Assert.That(resolvedPath!, Does.Not.Contain("wwwroot").IgnoreCase);

        // Verify EXIF metadata was stripped on re-encode
        using (var savedImg = await Image.LoadAsync(resolvedPath!))
        {
            Assert.That(savedImg.Metadata.ExifProfile, Is.Null);
        }

        var (traversalPath, _) = FileUploadHelper.ResolveClaimProofFile(
            env.WebHostEnvironment,
            "private:claims/../../appsettings.json");
        Assert.That(traversalPath, Is.Null);
    }

    [Test]
    public async Task PupAuthHelper_AccountLinking_PreventsPreHijack_VerifiedLocalTakeover_AndOidTenantMismatch()
    {
        using var env = new TestEnvironment();

        // 1. Unverified local account -> Entra link clears unverified password
        await env.CreateUserAsync(
            "unverified@iskolarngbayan.pup.edu.ph",
            "Unverified Student",
            studentNumber: "2023-00001-MN-0",
            emailConfirmed: false,
            password: "TempPassword123");

        var linked = await PupAuthHelper.FindOrCreateEntraUserAsync(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            "unverified@iskolarngbayan.pup.edu.ph",
            "Unverified Student",
            entraObjectId: "oid-12345",
            entraTenantId: "tid-99999");

        Assert.That(linked, Is.Not.Null);
        Assert.That(linked!.EmailConfirmed, Is.True);
        Assert.That(linked.PasswordHash, Is.Null);

        // 2. Mismatched OID for same email -> rejected
        var oidMismatch = await PupAuthHelper.FindOrCreateEntraUserAsync(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            "unverified@iskolarngbayan.pup.edu.ph",
            "Attacker",
            entraObjectId: "oid-attacker",
            entraTenantId: "tid-99999");
        Assert.That(oidMismatch, Is.Null);

        // 3. Mismatched Tenant ID for same OID -> rejected
        var tidMismatch = await PupAuthHelper.FindOrCreateEntraUserAsync(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            "unverified@iskolarngbayan.pup.edu.ph",
            "Unverified Student",
            entraObjectId: "oid-12345",
            entraTenantId: "tid-other");
        Assert.That(tidMismatch, Is.Null);

        // 4. Verified local password account (e.g. seeded Admin) -> NOT auto-linked by email alone
        await env.CreateUserAsync(
            "verifiedadmin@iskolarngbayan.pup.edu.ph",
            "Verified Admin",
            emailConfirmed: true,
            isAdmin: true,
            password: "AdminPassword123");

        var takeoverAttempt = await PupAuthHelper.FindOrCreateEntraUserAsync(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            "verifiedadmin@iskolarngbayan.pup.edu.ph",
            "External User",
            entraObjectId: "oid-external",
            entraTenantId: "tid-99999");
        Assert.That(takeoverAttempt, Is.Null);

        // 5. Unauthenticated principal with session key set must NOT resolve a user
        var controller = new HomeController(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            env.WebHostEnvironment,
            env.Configuration,
            NullLogger<HomeController>.Instance);
        TestEnvironment.AttachHttpContext(controller, null);
        controller.HttpContext.Session.SetString(PupAuthHelper.SessionKeyUserId, linked.Id);

        var resolved = await PupAuthHelper.ResolveCurrentUserAsync(
            controller.HttpContext,
            controller.HttpContext.User,
            env.DbContext,
            env.UserManager,
            env.RoleManager);
        Assert.That(resolved, Is.Null);
    }

    [Test]
    public async Task HomeController_Index_DashboardCountsAndRecentlyAdded_ReflectDatabaseState()
    {
        using var env = new TestEnvironment();
        var owner = await env.CreateUserAsync("owner@iskolarngbayan.pup.edu.ph", "Owner");
        var controller = new HomeController(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            env.WebHostEnvironment,
            env.Configuration,
            NullLogger<HomeController>.Instance);

        // 1. Empty database (logged out)
        TestEnvironment.AttachHttpContext(controller, null);
        var emptyView = (await controller.Index()) as ViewResult;
        Assert.That(emptyView, Is.Not.Null);
        var emptyVm = emptyView!.Model as DashboardViewModel;
        Assert.That(emptyVm, Is.Not.Null);
        Assert.That(emptyVm!.FoundItemsCount, Is.EqualTo(0));
        Assert.That(emptyVm.LostItemsCount, Is.EqualTo(0));
        Assert.That(emptyVm.TotalVisibleItemsCount, Is.EqualTo(0));
        Assert.That(emptyVm.ReunitedItemsCount, Is.EqualTo(0));
        Assert.That(emptyVm.RecentItems, Is.Empty);

        // 2. Add found, lost, hidden, and reunited items
        var now = DateTime.UtcNow;
        var foundItem = new Item
        {
            UserId = owner.Id,
            ItemType = "found",
            Title = "foundtest",
            Category = "Others",
            Description = "Found near Main",
            IdentifyingFeatures = "Blue tag",
            Location = "Main Building",
            DateOccurred = now,
            CreatedAt = now.AddMinutes(-10),
            Status = "Found",
            ModerationStatus = "Active"
        };
        var lostItem = new Item
        {
            UserId = owner.Id,
            ItemType = "lost",
            Title = "Black Wallet",
            Category = "Others",
            Description = "Lost at CEA",
            IdentifyingFeatures = "Leather",
            Location = "CEA",
            DateOccurred = now,
            CreatedAt = now.AddMinutes(-5),
            Status = "Lost",
            ModerationStatus = "Active"
        };
        var reunitedItem = new Item
        {
            UserId = owner.Id,
            ItemType = "found",
            Title = "Returned Keys",
            Category = "Others",
            Description = "Returned",
            IdentifyingFeatures = "Keychain",
            Location = "Lagoon",
            DateOccurred = now,
            CreatedAt = now.AddMinutes(-1),
            Status = "Reunited",
            ModerationStatus = "Archived"
        };
        var hiddenItem = new Item
        {
            UserId = owner.Id,
            ItemType = "lost",
            Title = "Hidden Draft",
            Category = "Others",
            Description = "Hidden",
            IdentifyingFeatures = "Secret",
            Location = "COC",
            DateOccurred = now,
            CreatedAt = now,
            Status = "Lost",
            ModerationStatus = "Archived",
            IsHidden = true
        };

        env.DbContext.Items.AddRange(foundItem, lostItem, reunitedItem, hiddenItem);
        await env.DbContext.SaveChangesAsync();

        // 3. Logged-in user on "lost" tab: counts must still reflect ALL visible items, not just the filtered tab
        TestEnvironment.AttachHttpContext(controller, owner);
        var lostTabView = (await controller.Index(tab: "lost")) as ViewResult;
        Assert.That(lostTabView, Is.Not.Null);
        var lostTabVm = lostTabView!.Model as DashboardViewModel;
        Assert.That(lostTabVm, Is.Not.Null);

        Assert.That(lostTabVm!.Items, Has.Count.EqualTo(1));
        Assert.That(lostTabVm.FoundItemsCount, Is.EqualTo(1));
        Assert.That(lostTabVm.LostItemsCount, Is.EqualTo(1));
        Assert.That(lostTabVm.TotalVisibleItemsCount, Is.EqualTo(2));
        Assert.That(lostTabVm.ReunitedItemsCount, Is.EqualTo(1));

        // Recently Added must exclude hiddenItem and reunitedItem, ordered newest-first
        Assert.That(lostTabVm.RecentItems, Has.Count.EqualTo(2));
        Assert.That(lostTabVm.RecentItems[0].Title, Is.EqualTo("Black Wallet"));
        Assert.That(lostTabVm.RecentItems[1].Title, Is.EqualTo("foundtest"));

        // 4. Delete reunitedItem -> counts and RecentItems update immediately
        env.DbContext.Items.Remove(reunitedItem);
        await env.DbContext.SaveChangesAsync();

        TestEnvironment.AttachHttpContext(controller, null);
        var afterDeleteView = (await controller.Index()) as ViewResult;
        Assert.That(afterDeleteView, Is.Not.Null);
        var afterDeleteVm = afterDeleteView!.Model as DashboardViewModel;
        Assert.That(afterDeleteVm, Is.Not.Null);
        Assert.That(afterDeleteVm!.FoundItemsCount, Is.EqualTo(1));
        Assert.That(afterDeleteVm.LostItemsCount, Is.EqualTo(1));
        Assert.That(afterDeleteVm.TotalVisibleItemsCount, Is.EqualTo(2));
        Assert.That(afterDeleteVm.ReunitedItemsCount, Is.EqualTo(0));
        Assert.That(afterDeleteVm.RecentItems, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task HomeController_Register_SetsEmailConfirmedFalse_AndLoginRejectsUnconfirmed()
    {
        using var env = new TestEnvironment();
        var controller = new HomeController(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            env.WebHostEnvironment,
            env.Configuration,
            NullLogger<HomeController>.Instance);
        TestEnvironment.AttachHttpContext(controller, null);

        await controller.Register(new RegisterUserInputModel
        {
            FullName = "Juan Dela Cruz",
            StudentNumber = "2023-11111-MN-0",
            Email = "juan@iskolarngbayan.pup.edu.ph",
            Password = "Password123"
        });

        var created = await env.UserManager.FindByEmailAsync("juan@iskolarngbayan.pup.edu.ph");
        Assert.That(created, Is.Not.Null);
        Assert.That(created!.EmailConfirmed, Is.False);

        await controller.Login("juan@iskolarngbayan.pup.edu.ph", "Password123");
        Assert.That(controller.TempData["ToastError"]?.ToString() ?? string.Empty, Does.Contain("not been verified"));
    }

    [Test]
    public async Task MessagesController_EnforcesIdentityVerification_Privacy_AndTwoStepHandover()
    {
        using var env = new TestEnvironment();
        var finder = await env.CreateUserAsync("finder@iskolarngbayan.pup.edu.ph", "Finder", "2023-00001-MN-0");
        var claimant = await env.CreateUserAsync("claimant@iskolarngbayan.pup.edu.ph", "Claimant", "2023-00002-MN-0");
        var outsider = await env.CreateUserAsync("outsider@iskolarngbayan.pup.edu.ph", "Outsider", "2023-00003-MN-0");

        var item = new Item
        {
            UserId = finder.Id,
            ItemType = "found",
            Title = "Scientific Calculator",
            Category = "Electronics",
            Description = "Casio fx-991ES",
            IdentifyingFeatures = "Initials JDC",
            Location = "Main Building",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.Add(item);
        await env.DbContext.SaveChangesAsync();

        var msgCtrl = new MessagesController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);

        // Claimant starts thread -> must NOT pre-populate SubmittedPupIdNumber/Name from profile
        TestEnvironment.AttachHttpContext(msgCtrl, claimant);
        await msgCtrl.StartThread(item.ItemId);
        await msgCtrl.StartThread(item.ItemId); // duplicate prevented
        Assert.That(await env.DbContext.Conversations.CountAsync(), Is.EqualTo(1));

        var conv = await env.DbContext.Conversations.FirstAsync();
        var claim = await env.DbContext.Claims.FirstAsync();
        Assert.That(claim.SubmittedPupIdNumber, Is.Null);
        Assert.That(claim.SubmittedPupIdName, Is.Null);

        // Finder cannot verify ID before claimant submits ID verification
        TestEnvironment.AttachHttpContext(msgCtrl, finder);
        await msgCtrl.VerifyHandover(conv.ConversationId, "Verified");
        await env.DbContext.Entry(conv).ReloadAsync();
        Assert.That(conv.HandoverStatus, Is.EqualTo("Awaiting ID Check"));

        // Claimant submits ID verification -> system message must NOT expose full student ID number
        TestEnvironment.AttachHttpContext(msgCtrl, claimant);
        var proofFile = TestEnvironment.CreateFormFile("id.png", "image/png", TestEnvironment.CreateValidPngBytes());
        await msgCtrl.SubmitIdVerification(conv.ConversationId, "2023-00002-MN-0", "Claimant", proofFile);

        var sysMessages = await env.DbContext.Messages
            .Where(m => m.ConversationId == conv.ConversationId && m.IsSystemMessage)
            .ToListAsync();
        Assert.That(sysMessages.Any(m => m.MessageContent.Contains("2023-00002-MN-0", StringComparison.Ordinal)), Is.False);

        // Claimant still cannot self-approve or skip to Completed
        await msgCtrl.VerifyHandover(conv.ConversationId, "Completed");
        await env.DbContext.Entry(conv).ReloadAsync();
        Assert.That(conv.HandoverStatus, Is.EqualTo("Awaiting ID Check"));

        // Outsider cannot fetch private ProofImage
        TestEnvironment.AttachHttpContext(msgCtrl, outsider);
        var proofResult = await msgCtrl.ProofImage(claim.ClaimId);
        Assert.That(proofResult, Is.InstanceOf<ForbidResult>());

        // Finder verifies ID -> Verified
        TestEnvironment.AttachHttpContext(msgCtrl, finder);
        await msgCtrl.VerifyHandover(conv.ConversationId, "Verified");
        await env.DbContext.Entry(conv).ReloadAsync();
        await env.DbContext.Entry(claim).ReloadAsync();
        Assert.That(conv.HandoverStatus, Is.EqualTo("Verified"));
        Assert.That(claim.Status, Is.EqualTo("Approved"));

        // Claimant completes handover -> Completed & Item Reunited
        TestEnvironment.AttachHttpContext(msgCtrl, claimant);
        await msgCtrl.VerifyHandover(conv.ConversationId, "Completed");
        await env.DbContext.Entry(conv).ReloadAsync();
        await env.DbContext.Entry(item).ReloadAsync();
        Assert.That(conv.HandoverStatus, Is.EqualTo("Completed"));
        Assert.That(item.Status, Is.EqualTo("Reunited"));
        Assert.That(item.ModerationStatus, Is.EqualTo("Archived"));
    }

    [Test]
    public async Task AdminController_ResolveClaim_RequiresSubmittedPupIdBeforeApproval()
    {
        using var env = new TestEnvironment();
        var admin = await env.CreateUserAsync("admin@iskolarngbayan.pup.edu.ph", "OSAS Admin", isAdmin: true);
        var finder = await env.CreateUserAsync("finder2@iskolarngbayan.pup.edu.ph", "Finder Two");
        var claimant = await env.CreateUserAsync("claimant2@iskolarngbayan.pup.edu.ph", "Claimant Two");

        var item = new Item
        {
            UserId = finder.Id,
            ItemType = "found",
            Title = "Student ID",
            Category = "IDs/Cards",
            Description = "PUP ID",
            IdentifyingFeatures = "Lanyard",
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
            UniqueDetails = "Lanyard",
            LostDateLocation = "CEA",
            Status = "Disputed",
            IsDisputed = true
        };
        env.DbContext.Claims.Add(claim);
        await env.DbContext.SaveChangesAsync();

        var adminCtrl = new AdminController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(adminCtrl, admin, isAdmin: true);

        await adminCtrl.ResolveClaim(claim.ClaimId, "Approve");
        await env.DbContext.Entry(claim).ReloadAsync();
        Assert.That(claim.Status, Is.EqualTo("Disputed"));

        claim.SubmittedPupIdNumber = "2023-99999-MN-0";
        claim.SubmittedPupIdName = "Claimant Two";
        await env.DbContext.SaveChangesAsync();

        await adminCtrl.ResolveClaim(claim.ClaimId, "Approve");
        await env.DbContext.Entry(claim).ReloadAsync();
        Assert.That(claim.Status, Is.EqualTo("Approved"));
        Assert.That(claim.IdVerifiedMatch, Is.True);
    }

    [Test]
    public void LoginView_RemovesUnsupportedWithoutLoginCta_PreservesLoginAndMicrosoftSignIn()
    {
        var viewPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "IskoFind", "Views", "Home", "Index.cshtml"));
        Assert.That(File.Exists(viewPath), Is.True, $"Expected view at {viewPath}");

        var content = File.ReadAllText(viewPath);
        Assert.That(content, Does.Not.Contain("Report Lost Item without Login").IgnoreCase);
        Assert.That(content, Does.Contain("Sign in with Microsoft"));
        Assert.That(content, Does.Contain("asp-action=\"Login\""));
    }

    [Test]
    public async Task HomeController_Index_HidesReunitedItemsFromPublicAndActiveFeeds_PreservesReunitedCountAndAdminView()
    {
        using var env = new TestEnvironment();
        var poster = await env.CreateUserAsync("poster@iskolarngbayan.pup.edu.ph", "Poster Iskolar");
        var admin = await env.CreateUserAsync("admin@iskolarngbayan.pup.edu.ph", "Admin User", isAdmin: true);

        env.DbContext.Items.AddRange(
            new Item
            {
                UserId = poster.Id,
                ItemType = "found",
                Title = "Active Umbrella",
                Category = "Personal",
                Description = "Blue folding umbrella",
                IdentifyingFeatures = "Sticker on handle",
                Location = "Main Building",
                DateOccurred = DateTime.UtcNow,
                Status = "Open",
                ModerationStatus = "Active"
            },
            new Item
            {
                UserId = poster.Id,
                ItemType = "lost",
                Title = "Active Calculator",
                Category = "Electronics",
                Description = "Casio scientific calculator",
                IdentifyingFeatures = "Initials on back",
                Location = "CEA",
                DateOccurred = DateTime.UtcNow,
                Status = "Open",
                ModerationStatus = "Active"
            },
            new Item
            {
                UserId = poster.Id,
                ItemType = "found",
                Title = "Reunited Wallet",
                Category = "Wallets",
                Description = "Brown leather wallet",
                IdentifyingFeatures = "PUP ID inside",
                Location = "Lagoon",
                DateOccurred = DateTime.UtcNow,
                Status = "Reunited",
                ModerationStatus = "Active"
            },
            new Item
            {
                UserId = poster.Id,
                ItemType = "lost",
                Title = "Returned Keys",
                Category = "Keys",
                Description = "Keychain with 2 keys",
                IdentifyingFeatures = "Maroon lanyard",
                Location = "Main Gate",
                DateOccurred = DateTime.UtcNow,
                Status = "Successfully Returned",
                ModerationStatus = "Active"
            });
        await env.DbContext.SaveChangesAsync();

        var homeCtrl = new HomeController(
            env.DbContext,
            env.UserManager,
            env.RoleManager,
            env.WebHostEnvironment,
            env.Configuration,
            NullLogger<HomeController>.Instance);
        TestEnvironment.AttachHttpContext(homeCtrl, user: null);

        foreach (var tab in new[] { "all", "lost", "found", "reunited" })
        {
            var res = await homeCtrl.Index(tab: tab);
            var view = res as ViewResult;
            Assert.That(view, Is.Not.Null);
            var vm = view!.Model as DashboardViewModel;
            Assert.That(vm, Is.Not.Null);

            Assert.That(vm!.Items.Any(i => i.Status is "Reunited" or "Successfully Returned"), Is.False);
            Assert.That(vm.RecentItems.Any(i => i.Status is "Reunited" or "Successfully Returned"), Is.False);
            Assert.That(vm.ReunitedItemsCount, Is.EqualTo(2));
            Assert.That(vm.LostItemsCount, Is.EqualTo(1));
            Assert.That(vm.FoundItemsCount, Is.EqualTo(1));
            Assert.That(vm.TotalVisibleItemsCount, Is.EqualTo(2));
        }

        // Admin console still retains reunited items for history and audit.
        var adminCtrl = new AdminController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(adminCtrl, admin, isAdmin: true);
        var adminRes = await adminCtrl.Index();
        var adminView = adminRes as ViewResult;
        Assert.That(adminView, Is.Not.Null);
        var adminVm = adminView!.Model as AdminDashboardViewModel;
        Assert.That(adminVm, Is.Not.Null);

        Assert.That(adminVm!.AllItems, Has.Count.EqualTo(4));
        Assert.That(adminVm.ReunitedItemsCount, Is.EqualTo(2));
    }

    [Test]
    public async Task StandardNonModeratorUser_CannotAccessAdminOrEscalateRole_AndProfileViewHidesToggle()
    {
        using var env = new TestEnvironment();
        var standardUser = await env.CreateUserAsync(
            "claimant.test@iskolarngbayan.pup.edu.ph",
            "Juan Dela Cruz (Test Claimant)",
            studentNumber: "2023-00002-MN-0",
            isAdmin: false,
            password: "TestClaimant123!");

        Assert.That(await env.UserManager.IsInRoleAsync(standardUser, PupAuthHelper.RoleStudent), Is.True);
        Assert.That(await env.UserManager.IsInRoleAsync(standardUser, PupAuthHelper.RoleAdmin), Is.False);

        // 1. AdminController has [Authorize(Roles = RoleAdmin)] and rejects non-admin access.
        var authAttr = typeof(AdminController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .FirstOrDefault();
        Assert.That(authAttr, Is.Not.Null);
        Assert.That(authAttr!.Roles, Is.EqualTo(PupAuthHelper.RoleAdmin));

        var adminCtrl = new AdminController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(adminCtrl, standardUser, isAdmin: false);
        var adminIndexRes = await adminCtrl.Index();
        var redirect = adminIndexRes as RedirectToActionResult;
        Assert.That(redirect, Is.Not.Null);
        Assert.That(redirect!.ActionName, Is.EqualTo("Index"));
        Assert.That(redirect.ControllerName, Is.EqualTo("Home"));

        // 2. ProfileController.ToggleModeratorRole forbids non-admin escalation even in Development.
        var profileCtrl = new ProfileController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(profileCtrl, standardUser, isAdmin: false);
        var toggleRes = await profileCtrl.ToggleModeratorRole();
        Assert.That(toggleRes, Is.InstanceOf<ForbidResult>());
        Assert.That(await env.UserManager.IsInRoleAsync(standardUser, PupAuthHelper.RoleAdmin), Is.False);

        // 3. Profile view hides the moderator switcher from non-admin users.
        var profileViewPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "IskoFind", "Views", "Profile", "Index.cshtml"));
        var profileContent = File.ReadAllText(profileViewPath);
        Assert.That(profileContent, Does.Not.Contain("Enable Moderator View"));
    }

    [Test]
    public async Task LogoAndFaviconAssets_ExistWithTransparentBackground()
    {
        var wwwroot = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "IskoFind", "wwwroot"));

        var logoPath = Path.Combine(wwwroot, "images", "hanapp-logo.png");
        var faviconPngPath = Path.Combine(wwwroot, "images", "hanapp-favicon.png");
        var faviconIcoPath = Path.Combine(wwwroot, "favicon.ico");

        Assert.That(File.Exists(logoPath), Is.True);
        Assert.That(File.Exists(faviconPngPath), Is.True);
        Assert.That(File.Exists(faviconIcoPath), Is.True);
        Assert.That(new FileInfo(faviconIcoPath).Length, Is.GreaterThan(0));

        using var logo = await Image.LoadAsync<Rgba32>(logoPath);
        Assert.That(logo[0, 0].A, Is.EqualTo(0));
        Assert.That(logo[logo.Width - 1, 0].A, Is.EqualTo(0));

        using var fav = await Image.LoadAsync<Rgba32>(faviconPngPath);
        Assert.That(fav[0, 0].A, Is.EqualTo(0));
    }

    [Test]
    public async Task MessagesController_StartThread_ClaimAndFoundButtons_CreateThreadParticipantsAndClaim_AndReuseExisting()
    {
        using var env = new TestEnvironment();
        var poster = await env.CreateUserAsync("poster.claim@iskolarngbayan.pup.edu.ph", "Poster Student");
        var actor = await env.CreateUserAsync("actor.claim@iskolarngbayan.pup.edu.ph", "Actor Student");

        var foundItem = new Item
        {
            UserId = poster.Id,
            ItemType = "found",
            Title = "Found Umbrella",
            Category = "Personal",
            Description = "Black umbrella",
            IdentifyingFeatures = "Wooden handle",
            Location = "Main Building",
            DateOccurred = DateTime.UtcNow,
            Status = "Found",
            ModerationStatus = "Active"
        };
        var lostItem = new Item
        {
            UserId = poster.Id,
            ItemType = "lost",
            Title = "Lost Calculator",
            Category = "Electronics",
            Description = "Scientific calculator",
            IdentifyingFeatures = "PUP sticker",
            Location = "CEA",
            DateOccurred = DateTime.UtcNow,
            Status = "Lost",
            ModerationStatus = "Active"
        };
        env.DbContext.Items.AddRange(foundItem, lostItem);
        await env.DbContext.SaveChangesAsync();

        var msgCtrl = new MessagesController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(msgCtrl, actor);

        // 1. Click "Claim" on a found item
        var claimRes = await msgCtrl.StartThread(foundItem.ItemId);
        var claimRedirect = claimRes as RedirectToActionResult;
        Assert.That(claimRedirect, Is.Not.Null);
        Assert.That(claimRedirect!.ActionName, Is.EqualTo("Index"));
        var claimConvId = (int)claimRedirect.RouteValues!["id"]!;

        var claimConv = await env.DbContext.Conversations
            .Include(c => c.Participants)
            .Include(c => c.Claims)
            .FirstOrDefaultAsync(c => c.ConversationId == claimConvId);
        Assert.That(claimConv, Is.Not.Null);
        Assert.That(claimConv!.Participants, Has.Count.EqualTo(2));
        Assert.That(claimConv.Claims, Has.Count.EqualTo(1));
        var claimRecord = claimConv.Claims.Single();
        Assert.That(claimRecord.ClaimantId, Is.EqualTo(actor.Id));
        Assert.That(claimRecord.FinderId, Is.EqualTo(poster.Id));

        // 2. Click "Claim" a second time -> reuses existing thread without creating duplicates
        var repeatRes = await msgCtrl.StartThread(foundItem.ItemId);
        var repeatRedirect = repeatRes as RedirectToActionResult;
        Assert.That(repeatRedirect, Is.Not.Null);
        Assert.That((int)repeatRedirect!.RouteValues!["id"]!, Is.EqualTo(claimConvId));
        Assert.That(await env.DbContext.Conversations.CountAsync(c => c.ItemId == foundItem.ItemId), Is.EqualTo(1));

        // 3. Click "Found" on a lost item
        var foundRes = await msgCtrl.StartThread(lostItem.ItemId);
        var foundRedirect = foundRes as RedirectToActionResult;
        Assert.That(foundRedirect, Is.Not.Null);
        Assert.That(foundRedirect!.ActionName, Is.EqualTo("Index"));
        var foundConvId = (int)foundRedirect.RouteValues!["id"]!;

        var foundConv = await env.DbContext.Conversations
            .Include(c => c.Participants)
            .Include(c => c.Claims)
            .FirstOrDefaultAsync(c => c.ConversationId == foundConvId);
        Assert.That(foundConv, Is.Not.Null);
        Assert.That(foundConv!.Participants, Has.Count.EqualTo(2));
        Assert.That(foundConv.Claims, Has.Count.EqualTo(1));
        var foundRecord = foundConv.Claims.Single();
        Assert.That(foundRecord.ClaimantId, Is.EqualTo(poster.Id));
        Assert.That(foundRecord.FinderId, Is.EqualTo(actor.Id));
    }

    [Test]
    public async Task SeedDataHelper_RestoresPrimaryAdminRole_KeepsClaimantStudentOnly_AndAvoidsDuplicates()
    {
        using var env = new TestEnvironment();

        var primary = await env.CreateUserAsync(
            SeedDataHelper.PrimaryAdminEmail,
            "Primary Admin",
            studentNumber: "2023-00001-MN-0",
            isAdmin: false,
            password: "PrimaryPassword123!");

        var claimant = await env.CreateUserAsync(
            SeedDataHelper.SecondaryStandardEmail,
            "Juan Dela Cruz (Test Claimant)",
            studentNumber: "2023-00002-MN-0",
            isAdmin: true,
            password: "TestClaimant123!");

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["HanappSeed:Email"] = SeedDataHelper.PrimaryAdminEmail,
                ["HanappSeed:Password"] = "PrimaryPassword123!",
                ["HanappSeed:MakeAdmin"] = "false",
                ["HanappSeed:SecondaryUser:Email"] = SeedDataHelper.SecondaryStandardEmail,
                ["HanappSeed:SecondaryUser:Password"] = "TestClaimant123!",
                ["HanappSeed:SecondaryUser:FullName"] = "Juan Dela Cruz (Test Claimant)",
                ["HanappSeed:SecondaryUser:StudentNumber"] = "2023-00002-MN-0"
            })
            .Build();

        await SeedDataHelper.ReconcileAndSeedAsync(
            env.DbContext, env.UserManager, env.RoleManager, config, isDevelopment: true);
        await SeedDataHelper.ReconcileAndSeedAsync(
            env.DbContext, env.UserManager, env.RoleManager, config, isDevelopment: false);

        Assert.That(await env.DbContext.Users.CountAsync(u => u.Email == SeedDataHelper.PrimaryAdminEmail), Is.EqualTo(1));
        Assert.That(await env.DbContext.Users.CountAsync(u => u.Email == SeedDataHelper.SecondaryStandardEmail), Is.EqualTo(1));

        Assert.That(await env.UserManager.IsInRoleAsync(primary, PupAuthHelper.RoleAdmin), Is.True);
        Assert.That(await env.UserManager.IsInRoleAsync(primary, PupAuthHelper.RoleStudent), Is.True);

        Assert.That(await env.UserManager.IsInRoleAsync(claimant, PupAuthHelper.RoleAdmin), Is.False);
        Assert.That(await env.UserManager.IsInRoleAsync(claimant, PupAuthHelper.RoleStudent), Is.True);

        var navbarPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "IskoFind", "Views", "Shared", "_AppNavbar.cshtml"));
        var navbarContent = File.ReadAllText(navbarPath);
        Assert.That(navbarContent, Does.Contain("@if (isAdmin)"));
    }

    [Test]
    public async Task ProfileController_ToggleModeratorRole_ReversiblySwitchesSessionViewMode_WhileKeepingDbAdminRoleIntact()
    {
        using var env = new TestEnvironment();
        var adminUser = await env.CreateUserAsync(
            "admin.toggle@iskolarngbayan.pup.edu.ph",
            "Admin User",
            studentNumber: "2023-00003-MN-0",
            isAdmin: true,
            password: "AdminPassword123!");

        var profileCtrl = new ProfileController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        TestEnvironment.AttachHttpContext(profileCtrl, adminUser, isAdmin: true);

        // 1. Admin switches to Student view -> persisted in Session, DB Admin role remains intact
        var toStudent = await profileCtrl.ToggleModeratorRole();
        var redirect1 = toStudent as RedirectToActionResult;
        Assert.That(redirect1, Is.Not.Null);
        Assert.That(redirect1!.ActionName, Is.EqualTo(nameof(ProfileController.Index)));
        Assert.That(PupAuthHelper.IsStudentPreviewMode(profileCtrl.HttpContext), Is.True);
        Assert.That(await env.UserManager.IsInRoleAsync(adminUser, PupAuthHelper.RoleAdmin), Is.True);
        Assert.That(await PupAuthHelper.IsEffectiveAdminViewAsync(profileCtrl.HttpContext, env.UserManager, adminUser), Is.False);

        // 2. While in Student preview mode, AdminController is blocked for that session
        var adminCtrl = new AdminController(env.DbContext, env.UserManager, env.RoleManager, env.WebHostEnvironment);
        adminCtrl.ControllerContext = new ControllerContext { HttpContext = profileCtrl.HttpContext };
        adminCtrl.TempData = profileCtrl.TempData;
        adminCtrl.Url = profileCtrl.Url;
        var blockedAdminRes = await adminCtrl.Index();
        var blockedRedirect = blockedAdminRes as RedirectToActionResult;
        Assert.That(blockedRedirect, Is.Not.Null);
        Assert.That(blockedRedirect!.ControllerName, Is.EqualTo("Home"));

        // 3. Admin switches back to Admin view -> effective Admin view and AdminController access restored
        var toAdmin = await profileCtrl.ToggleModeratorRole();
        var redirect2 = toAdmin as RedirectToActionResult;
        Assert.That(redirect2, Is.Not.Null);
        Assert.That(redirect2!.ActionName, Is.EqualTo(nameof(ProfileController.Index)));
        Assert.That(PupAuthHelper.IsStudentPreviewMode(profileCtrl.HttpContext), Is.False);
        Assert.That(await PupAuthHelper.IsEffectiveAdminViewAsync(profileCtrl.HttpContext, env.UserManager, adminUser), Is.True);

        var allowedAdminRes = await adminCtrl.Index();
        Assert.That(allowedAdminRes, Is.InstanceOf<ViewResult>());
    }
}
