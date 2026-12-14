using System.Security.Claims;
using IskoFind.Data;
using IskoFind.Models.Entities;
using IskoFind.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using SecurityClaim = System.Security.Claims.Claim;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(2);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 6;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = false;
})
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

var azureAd = builder.Configuration.GetSection("AzureAd");
var instance = (azureAd["Instance"] ?? "https://login.microsoftonline.com/").TrimEnd('/');
var tenantId = string.IsNullOrWhiteSpace(azureAd["TenantId"]) ? "common" : azureAd["TenantId"]!.Trim();
var clientId = string.IsNullOrWhiteSpace(azureAd["ClientId"])
    ? PupAuthHelper.PlaceholderClientId
    : azureAd["ClientId"]!.Trim();
var clientSecret = azureAd["ClientSecret"]?.Trim();
var callbackPath = string.IsNullOrWhiteSpace(azureAd["CallbackPath"]) ? "/signin-oidc" : azureAd["CallbackPath"]!.Trim();

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
})
.AddCookie(options =>
{
    options.LoginPath = "/";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(2);
    options.SlidingExpiration = true;

    options.Events = new CookieAuthenticationEvents
    {
        OnValidatePrincipal = async context =>
        {
            var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return;

            var dbContext = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var isSuspended = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => (bool?)u.IsSuspended)
                .FirstOrDefaultAsync();

            if (isSuspended == true)
            {
                context.RejectPrincipal();
                context.HttpContext.Session.Remove(PupAuthHelper.SessionKeyUserId);
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        }
    };
})
.AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, options =>
{
    options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.Authority = $"{instance}/{tenantId}/v2.0";
    options.ClientId = clientId;
    if (!string.IsNullOrWhiteSpace(clientSecret))
    {
        options.ClientSecret = clientSecret;
        options.ResponseType = OpenIdConnectResponseType.Code;
    }
    else
    {
        options.ResponseType = OpenIdConnectResponseType.IdToken;
    }

    options.CallbackPath = callbackPath;
    options.SaveTokens = true;
    options.GetClaimsFromUserInfoEndpoint = false;
    options.MapInboundClaims = false;

    options.Scope.Clear();
    options.Scope.Add("openid");
    options.Scope.Add("profile");
    options.Scope.Add("email");

    options.TokenValidationParameters.NameClaimType = "name";
    options.TokenValidationParameters.RoleClaimType = ClaimTypes.Role;
    options.TokenValidationParameters.ValidateIssuer = !tenantId.Equals("common", StringComparison.OrdinalIgnoreCase)
                                                      && !tenantId.Equals("organizations", StringComparison.OrdinalIgnoreCase);

    options.Events = new OpenIdConnectEvents
    {
        OnTokenValidated = async context =>
        {
            var services = context.HttpContext.RequestServices;
            var logger = services
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("MicrosoftOidc");
            var tempDataFactory = services
                .GetRequiredService<ITempDataDictionaryFactory>();

            var email = PupAuthHelper.ExtractEmail(context.Principal);
            if (!PupAuthHelper.IsValidPupStudentEmail(email))
            {
                var rejectedEmail = string.IsNullOrWhiteSpace(email) ? "(no email claim returned)" : email;
                logger.LogWarning("Rejected Microsoft sign-in for non-PUP email: {Email}", rejectedEmail);

                var tempData = tempDataFactory.GetTempData(context.HttpContext);
                tempData["ToastError"] = $"Access denied: '{rejectedEmail}' is not a valid @iskolarngbayan.pup.edu.ph account.";
                tempData.Save();

                context.Fail("Only @iskolarngbayan.pup.edu.ph accounts are allowed.");
                return;
            }

            var dbContext = services.GetRequiredService<ApplicationDbContext>();
            var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

            var displayName = PupAuthHelper.ExtractDisplayName(context.Principal, email!);
            var entraObjectId = PupAuthHelper.ExtractEntraObjectId(context.Principal);
            var entraTenantId = PupAuthHelper.ExtractEntraTenantId(context.Principal);

            var user = await PupAuthHelper.FindOrCreateEntraUserAsync(
                dbContext,
                userManager,
                roleManager,
                email!,
                displayName,
                entraObjectId,
                entraTenantId);

            if (user == null)
            {
                logger.LogError("Failed to provision or resolve database user for PUP email {Email}.", email);

                var tempData = tempDataFactory.GetTempData(context.HttpContext);
                tempData["ToastError"] = "Unable to complete account sign-in. Please try again.";
                tempData.Save();

                context.Fail("Unable to provision user account.");
                return;
            }

            if (user.IsSuspended)
            {
                logger.LogWarning("Rejected Microsoft sign-in for suspended account {Email}.", user.Email);

                var tempData = tempDataFactory.GetTempData(context.HttpContext);
                tempData["ToastError"] = "This account is currently suspended by OSAS Moderation.";
                tempData.Save();

                context.Fail("Account is suspended.");
                return;
            }

            // Normalize claims on the cookie principal so NameIdentifier and Role claims match ASP.NET Core Identity
            if (context.Principal?.Identity is ClaimsIdentity identity)
            {
                var existingNameId = identity.FindFirst(ClaimTypes.NameIdentifier);
                if (existingNameId != null)
                {
                    identity.RemoveClaim(existingNameId);
                }
                identity.AddClaim(new SecurityClaim(ClaimTypes.NameIdentifier, user.Id));

                if (!identity.HasClaim(c => c.Type == ClaimTypes.Email))
                    identity.AddClaim(new SecurityClaim(ClaimTypes.Email, user.Email ?? email!));

                if (!identity.HasClaim(c => c.Type == ClaimTypes.Name))
                    identity.AddClaim(new SecurityClaim(ClaimTypes.Name, user.FullName));

                if (!string.IsNullOrWhiteSpace(user.EntraObjectId) && !identity.HasClaim(c => c.Type == "oid"))
                    identity.AddClaim(new SecurityClaim("oid", user.EntraObjectId));

                var roles = await userManager.GetRolesAsync(user);
                foreach (var role in roles)
                {
                    if (!identity.HasClaim(c => c.Type == ClaimTypes.Role && c.Value == role))
                    {
                        identity.AddClaim(new SecurityClaim(ClaimTypes.Role, role));
                    }
                }
            }

            context.HttpContext.Session.SetString(PupAuthHelper.SessionKeyUserId, user.Id);

            var successTempData = tempDataFactory.GetTempData(context.HttpContext);
            successTempData["ToastSuccess"] = $"Mabuhay, {user.FullName}!";
            successTempData.Save();

            logger.LogInformation("Microsoft sign-in succeeded for PUP account {Email}.", user.Email);
        },
        OnAuthenticationFailed = context =>
        {
            var logger = context.HttpContext.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("MicrosoftOidc");
            var tempDataFactory = context.HttpContext.RequestServices
                .GetRequiredService<ITempDataDictionaryFactory>();

            logger.LogError(context.Exception, "Microsoft OpenID Connect authentication failed.");
            var tempData = tempDataFactory.GetTempData(context.HttpContext);
            tempData["ToastError"] = $"Microsoft sign-in failed: {context.Exception.Message}";
            tempData.Save();

            context.HandleResponse();
            context.Response.Redirect("/");
            return Task.CompletedTask;
        },
        OnRemoteFailure = context =>
        {
            var logger = context.HttpContext.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("MicrosoftOidc");
            var tempDataFactory = context.HttpContext.RequestServices
                .GetRequiredService<ITempDataDictionaryFactory>();

            var reason = context.Failure?.Message ?? "Microsoft authentication failed or was cancelled.";
            logger.LogWarning(context.Failure, "Microsoft OpenID Connect remote failure: {Reason}", reason);

            var tempData = tempDataFactory.GetTempData(context.HttpContext);
            if (tempData["ToastError"] == null)
            {
                tempData["ToastError"] = reason;
                tempData.Save();
            }

            context.HandleResponse();
            context.Response.Redirect("/");
            return Task.CompletedTask;
        }
    };
});

var app = builder.Build();
// Development-only local account seeding
if (app.Environment.IsDevelopment())
{
    await SeedLocalAccountAsync(app.Services, builder.Configuration);
}
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();

static async Task SeedLocalAccountAsync(
    IServiceProvider services,
    IConfiguration configuration)
{
    var email = configuration["HanappSeed:Email"];
    var password = configuration["HanappSeed:Password"];
    var fullName = configuration["HanappSeed:FullName"];

    // Do nothing if credentials aren't configured.
    if (string.IsNullOrWhiteSpace(email) ||
        string.IsNullOrWhiteSpace(password))
    {
        return;
    }

    using var scope = services.CreateScope();

    var userManager = scope.ServiceProvider
        .GetRequiredService<UserManager<ApplicationUser>>();

    var roleManager = scope.ServiceProvider
        .GetRequiredService<RoleManager<IdentityRole>>();

    // Ensure Student and Admin roles exist.
    await PupAuthHelper.EnsureRolesExistAsync(roleManager);

    // Look for an existing account.
    var user = await userManager.FindByEmailAsync(email);

    if (user == null)
    {
        user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName ?? email,
            IsSuspended = false,
            CreatedAt = DateTime.UtcNow
        };

        // Creates the account and hashes the password.
        var result = await userManager.CreateAsync(user, password);

        if (!result.Succeeded)
        {
            throw new Exception(string.Join(
                "; ",
                result.Errors.Select(e => e.Description)));
        }

        Console.WriteLine($"Created local account: {email}");
    }
    else if (!await userManager.HasPasswordAsync(user))
    {
        // Give an existing externally-created account
        // a local password if it doesn't already have one.
        var result = await userManager.AddPasswordAsync(user, password);

        if (!result.Succeeded)
        {
            throw new Exception(string.Join(
                "; ",
                result.Errors.Select(e => e.Description)));
        }

        Console.WriteLine($"Added local password to: {email}");
    }

    // Always ensure the Student role.
    if (!await userManager.IsInRoleAsync(
        user, PupAuthHelper.RoleStudent))
    {
        var result = await userManager.AddToRoleAsync(
            user, PupAuthHelper.RoleStudent);

        if (!result.Succeeded)
        {
            throw new Exception(string.Join(
                "; ",
                result.Errors.Select(e => e.Description)));
        }
    }

    // Optional development Admin assignment.
    var makeAdmin = bool.TryParse(
        configuration["HanappSeed:MakeAdmin"],
        out var enabled) && enabled;

    if (makeAdmin &&
        !await userManager.IsInRoleAsync(
            user, PupAuthHelper.RoleAdmin))
    {
        var result = await userManager.AddToRoleAsync(
            user, PupAuthHelper.RoleAdmin);

        if (!result.Succeeded)
        {
            throw new Exception(string.Join(
                "; ",
                result.Errors.Select(e => e.Description)));
        }

        Console.WriteLine($"Granted development Admin role to: {email}");
    }

    Console.WriteLine("Local account seeding completed.");
}
