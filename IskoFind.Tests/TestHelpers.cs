using System.Security.Claims;
using IskoFind.Data;
using IskoFind.Models.Entities;
using IskoFind.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;
using SecurityClaim = System.Security.Claims.Claim;

namespace IskoFind.Tests;

internal sealed class TestEnvironment : IDisposable
{
    private readonly SqliteConnection _connection;
    public ApplicationDbContext DbContext { get; }
    public UserManager<ApplicationUser> UserManager { get; }
    public RoleManager<IdentityRole> RoleManager { get; }
    public IWebHostEnvironment WebHostEnvironment { get; }
    public IConfiguration Configuration { get; }
    public string TempRoot { get; }

    public TestEnvironment(params IInterceptor[] interceptors)
    {
        TempRoot = Path.Combine(Path.GetTempPath(), "IskoFindTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(TempRoot, "wwwroot"));

        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(_connection);

        if (interceptors.Length > 0)
        {
            optionsBuilder.AddInterceptors(interceptors);
        }

        DbContext = new ApplicationDbContext(optionsBuilder.Options);
        DbContext.Database.EnsureCreated();

        var userStore = new UserStore<ApplicationUser>(DbContext);
        var roleStore = new RoleStore<IdentityRole>(DbContext);

        var identityOptions = new IdentityOptions();
        identityOptions.User.RequireUniqueEmail = true;
        identityOptions.Password.RequiredLength = 6;
        identityOptions.Password.RequireNonAlphanumeric = false;
        identityOptions.Password.RequireUppercase = false;

        UserManager = new UserManager<ApplicationUser>(
            userStore,
            Options.Create(identityOptions),
            new PasswordHasher<ApplicationUser>(),
            new[] { new UserValidator<ApplicationUser>() },
            new[] { new PasswordValidator<ApplicationUser>() },
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<ApplicationUser>>.Instance);

        RoleManager = new RoleManager<IdentityRole>(
            roleStore,
            new[] { new RoleValidator<IdentityRole>() },
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            NullLogger<RoleManager<IdentityRole>>.Instance);

        WebHostEnvironment = new FakeWebHostEnvironment(TempRoot);
        Configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
    }

    public async Task<ApplicationUser> CreateUserAsync(
        string email,
        string fullName,
        string? studentNumber = null,
        bool emailConfirmed = true,
        bool isAdmin = false,
        bool isSuspended = false,
        string? password = null)
    {
        await PupAuthHelper.EnsureRolesExistAsync(RoleManager);

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = emailConfirmed,
            FullName = fullName,
            StudentNumber = studentNumber,
            IsSuspended = isSuspended,
            CreatedAt = DateTime.UtcNow
        };

        var res = password != null
            ? await UserManager.CreateAsync(user, password)
            : await UserManager.CreateAsync(user);

        if (!res.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", res.Errors.Select(e => e.Description)));
        }

        await UserManager.AddToRoleAsync(user, PupAuthHelper.RoleStudent);
        if (isAdmin)
        {
            await UserManager.AddToRoleAsync(user, PupAuthHelper.RoleAdmin);
        }

        return user;
    }

    public static RecordingAuthenticationService AttachHttpContext(
        Controller controller,
        ApplicationUser? user,
        bool isAdmin = false)
    {
        var authService = new RecordingAuthenticationService();
        var services = new ServiceCollection();
        services.AddSingleton<IAuthenticationService>(authService);
        services.AddSingleton<IUrlHelperFactory, UrlHelperFactory>();
        var sp = services.BuildServiceProvider();

        var httpContext = new DefaultHttpContext
        {
            RequestServices = sp,
            Session = new InMemorySession()
        };

        if (user != null)
        {
            var claims = new List<SecurityClaim>
            {
                new(ClaimTypes.NameIdentifier, user.Id),
                new(ClaimTypes.Name, user.FullName),
                new(ClaimTypes.Email, user.Email ?? string.Empty)
            };
            if (isAdmin)
            {
                claims.Add(new SecurityClaim(ClaimTypes.Role, PupAuthHelper.RoleAdmin));
            }

            httpContext.User = new ClaimsPrincipal(
                new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
        }

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext
        };
        controller.TempData = new TempDataDictionary(httpContext, new InMemoryTempDataProvider());
        controller.Url = new StubUrlHelper();
        return authService;
    }

    public static IFormFile CreateFormFile(string fileName, string contentType, byte[] bytes)
    {
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "file", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    public static byte[] CreateValidPngBytes(int width = 10, int height = 10, bool withExif = false)
    {
        using var img = new Image<Rgba32>(width, height);
        if (withExif)
        {
            var exif = new ExifProfile();
            exif.SetValue(ExifTag.Software, "SensitiveTestCamera");
            img.Metadata.ExifProfile = exif;
        }
        using var ms = new MemoryStream();
        img.SaveAsPng(ms);
        return ms.ToArray();
    }

    public void Dispose()
    {
        UserManager.Dispose();
        RoleManager.Dispose();
        DbContext.Dispose();
        _connection.Dispose();
        if (Directory.Exists(TempRoot))
        {
            try { Directory.Delete(TempRoot, recursive: true); } catch { }
        }
    }

    private sealed class FakeWebHostEnvironment(string root) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "IskoFind.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class InMemorySession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new();
        public bool IsAvailable => true;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public IEnumerable<string> Keys => _store.Keys;
        public void Clear() => _store.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
    }

    private sealed class InMemoryTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    internal sealed class RecordingAuthenticationService : IAuthenticationService
    {
        public int SignInCount { get; private set; }
        public int SignOutCount { get; private set; }
        public ClaimsPrincipal? LastSignedInPrincipal { get; private set; }

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(AuthenticateResult.NoResult());
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        {
            SignInCount++;
            LastSignedInPrincipal = principal;
            return Task.CompletedTask;
        }

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            SignOutCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class StubUrlHelper : IUrlHelper
    {
        public ActionContext ActionContext { get; } = new();
        public string? Action(UrlActionContext actionContext) =>
            $"/{actionContext.Controller ?? "Messages"}/{actionContext.Action}";
        public string? Content(string? contentPath) => contentPath;
        public bool IsLocalUrl(string? url) => !string.IsNullOrEmpty(url) && url.StartsWith('/');
        public string? Link(string? routeName, object? values) => "/";
        public string? RouteUrl(UrlRouteContext routeContext) => "/";
    }
}
