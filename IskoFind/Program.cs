using System.Security.Claims;
using IskoFind.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(2);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var azureAd = builder.Configuration.GetSection("AzureAd");
var instance = (azureAd["Instance"] ?? "https://login.microsoftonline.com/").TrimEnd('/');
var tenantId = string.IsNullOrWhiteSpace(azureAd["TenantId"]) ? "common" : azureAd["TenantId"]!.Trim();
var clientId = string.IsNullOrWhiteSpace(azureAd["ClientId"])
    ? "00000000-0000-0000-0000-000000000000"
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
    options.TokenValidationParameters.ValidateIssuer = !tenantId.Equals("common", StringComparison.OrdinalIgnoreCase)
                                                      && !tenantId.Equals("organizations", StringComparison.OrdinalIgnoreCase);

    options.Events = new OpenIdConnectEvents
    {
        OnTokenValidated = context =>
        {
            var logger = context.HttpContext.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger("MicrosoftOidc");
            var tempDataFactory = context.HttpContext.RequestServices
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
                return Task.CompletedTask;
            }

            var displayName = PupAuthHelper.ExtractDisplayName(context.Principal, email!);
            var user = PupAuthHelper.FindOrCreateInMemoryUser(email!, displayName);

            // Normalize claims on the cookie principal
            if (context.Principal?.Identity is ClaimsIdentity identity)
            {
                if (!identity.HasClaim(c => c.Type == ClaimTypes.Email))
                    identity.AddClaim(new Claim(ClaimTypes.Email, user.Email));
                if (!identity.HasClaim(c => c.Type == ClaimTypes.Name))
                    identity.AddClaim(new Claim(ClaimTypes.Name, user.FullName));
                if (!identity.HasClaim(c => c.Type == ClaimTypes.NameIdentifier))
                    identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user.Id));
            }

            context.HttpContext.Session.SetString(PupAuthHelper.SessionKeyUserId, user.Id);

            var successTempData = tempDataFactory.GetTempData(context.HttpContext);
            successTempData["ToastSuccess"] = $"Mabuhay, {user.FullName}!";
            successTempData.Save();

            logger.LogInformation("Microsoft sign-in succeeded for PUP account {Email}.", user.Email);
            return Task.CompletedTask;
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
