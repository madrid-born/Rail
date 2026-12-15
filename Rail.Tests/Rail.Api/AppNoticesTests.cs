using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Rail.Api.Controllers;
using Rail.Api.Models;
using Rail.Api.Services;
using Xunit;

namespace Rail.Tests.Api;

public class AppNoticesTests
{
    private const string Admin = "/api/admin/notices";
    private const string Dashboard = "/api/dashboard/notices";
    private const string App = "/api/app/notices";
    private const string Android = "?platform=Android&version=1.0";

    [Fact]
    public async Task PushRequiresAdminAndReportsWhenFirebaseIsUnconfigured()
    {
        const string path = "/api/admin/push-notifications";
        await using var host = new NoticeHost();
        using var guest = host.NewClient();
        using var dashboard = await host.SignIn("push-dashboard", AppNotices.DashboardRole);
        using var admin = await host.SignIn("push-admin", AppNotices.AdminRole);
        var request = new SendPushRequest("Rail", "A service announcement");

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync(path, request)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dashboard.PostAsJsonAsync(path, request)).StatusCode);
        var status = (await admin.GetFromJsonAsync<PushStatus>(path + "/status"))!;
        Assert.False(status.Configured);
        Assert.True(status.SupportsIos);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(path, request with { Title = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(path, new { request.Title, request.Message, Platform = "Windows" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(path, request with { Platform = (PushPlatform)99 })).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await admin.PostAsJsonAsync(path, new { request.Title, request.Message })).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await admin.PostAsJsonAsync(path, request with { Platform = PushPlatform.Ios })).StatusCode);
    }

    [Fact]
    public async Task AdminPublishesAndArchivesWithRevisionChecksAndDashboardRemainsReadOnly()
    {
        await using var host = new NoticeHost();
        using var admin = await host.SignIn("admin", AppNotices.AdminRole);
        using var dashboard = await host.SignIn("dashboard", AppNotices.DashboardRole);
        using var guest = host.NewClient();
        var draft = Notice("Weekend service") with { Enabled = false };

        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(Dashboard)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dashboard.PostAsJsonAsync(Admin, draft)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dashboard.GetAsync(Dashboard + "/recipients?search=admin")).StatusCode);
        var recipients = await admin.GetFromJsonAsync<NoticeRecipientOption[]>(Dashboard + "/recipients?search=ADMin");
        Assert.Equal("admin", Assert.Single(recipients!).Id);

        using var created = await admin.PostAsJsonAsync(Admin, draft);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var saved = (await created.Content.ReadFromJsonAsync<SavedAppNotice>())!;
        Assert.Equal($"{Dashboard}/{saved.Id}", created.Headers.Location?.AbsolutePath);
        var filtered = await dashboard.GetFromJsonAsync<DashboardNoticePage>(Dashboard + "?status=Disabled&search=Weekend");
        Assert.Equal(saved.Id, Assert.Single(filtered!.Items).Id);
        Assert.Empty((await guest.GetFromJsonAsync<AppNoticesResponse>(App + Android))!.Notices);

        var path = $"{Admin}/{saved.Id}?revision={saved.Revision}";
        using var published = await admin.PutAsJsonAsync(path, draft with { Enabled = true });
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var current = (await published.Content.ReadFromJsonAsync<SavedAppNotice>())!;
        Assert.Equal(saved.Id, current.Id);
        Assert.NotEqual(saved.Revision, current.Revision);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync(path)).StatusCode);
        Assert.Equal(saved.Id, Assert.Single((await guest.GetFromJsonAsync<AppNoticesResponse>(App + Android))!.Notices).Id);
        Assert.Equal(HttpStatusCode.NoContent,
            (await admin.DeleteAsync($"{Admin}/{saved.Id}?revision={current.Revision}")).StatusCode);
        Assert.Empty((await guest.GetFromJsonAsync<AppNoticesResponse>(App + Android))!.Notices);
        var summary = await dashboard.GetFromJsonAsync<Dictionary<AppNoticeStatus, int>>(Dashboard + "/summary");
        Assert.Equal(1, summary![AppNoticeStatus.Archived]);
        Assert.Equal(0, summary[AppNoticeStatus.Active]);
    }

    [Fact]
    public async Task SelectedOffersStayPrivateAndAnAccountDismissalAppliesToASecondClient()
    {
        await using var host = new NoticeHost();
        using var admin = await host.SignIn("admin", AppNotices.AdminRole);
        using var selected = await host.SignIn("rider");
        using var other = await host.SignIn("other");
        using var guest = host.NewClient();
        var guestNotice = await Publish(admin, Notice("Guest offer") with { Audience = AppNoticeAudience.Guests });
        var offer = Notice("Selected offer") with
        {
            Kind = AppNoticeKind.Offer,
            Audience = AppNoticeAudience.SelectedUsers,
            DisplayRule = AppNoticeDisplayRule.OncePerAccount,
            Platform = AppPlatform.Android,
            TargetUserIds = ["rider"]
        };
        using var unknown = await admin.PostAsJsonAsync(Admin, offer with { TargetUserIds = ["unknown"] });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        var selectedNotice = await Publish(admin, offer);

        using var guestResponse = await guest.GetAsync(App + Android);
        Assert.True(guestResponse.Headers.CacheControl!.NoStore);
        var guestBody = (await guestResponse.Content.ReadFromJsonAsync<AppNoticesResponse>())!;
        Assert.Equal(guestNotice.Id, Assert.Single(guestBody.Notices).Id);
        var otherBody = (await other.GetFromJsonAsync<AppNoticesResponse>(App + Android))!;
        Assert.Empty(otherBody.Notices);
        using var riderResponse = await selected.GetAsync(App + Android);
        var riderJson = await riderResponse.Content.ReadFromJsonAsync<JsonElement>();
        var riderNotice = Assert.Single(riderJson.GetProperty("notices").EnumerateArray());
        Assert.Equal(selectedNotice.Id, riderNotice.GetProperty("id").GetGuid());
        Assert.False(riderNotice.TryGetProperty("targetUserIds", out _));

        var dismissal = $"{App}/{selectedNotice.Id}/dismissal";
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PutAsync(dismissal + Android, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsync(dismissal + Android, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await selected.PutAsync(dismissal + "?platform=Windows&version=1.0", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await selected.PutAsync(dismissal + Android, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await selected.PutAsync(dismissal + Android, null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await selected.PostAsync("/api/authentication/logout", null)).StatusCode);
        host.Clock.Advance(AccountSessions.LoginWindow);
        using var secondDevice = await host.SignIn("rider");
        Assert.Empty((await secondDevice.GetFromJsonAsync<AppNoticesResponse>(App + Android))!.Notices);
        var details = (await admin.GetFromJsonAsync<DashboardNoticeDetails>($"{Dashboard}/{selectedNotice.Id}"))!;
        Assert.Equal(1, details.AccountDismissalCount);
        Assert.Equal("rider", Assert.Single(details.TargetUserIds));

        using var retargeted = await admin.PutAsJsonAsync($"{Admin}/{selectedNotice.Id}?revision={details.Revision}",
            offer with { TargetUserIds = ["other"] });
        Assert.Equal(HttpStatusCode.OK, retargeted.StatusCode);
        var otherAfterEdit = (await other.GetFromJsonAsync<AppNoticesResponse>(App + Android))!;
        Assert.Equal(selectedNotice.Id, Assert.Single(otherAfterEdit.Notices).Id);
        var revised = (await admin.GetFromJsonAsync<DashboardNoticeDetails>($"{Dashboard}/{selectedNotice.Id}"))!;
        Assert.Equal("other", Assert.Single(revised.TargetUserIds));
        Assert.Equal(1, revised.AccountDismissalCount);

        guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "expired-or-invalid");
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(App + Android)).StatusCode);
    }

    [Fact]
    public async Task MandatoryVersionWinsAndScheduleAndVersionBoundariesAreRespected()
    {
        await using var host = new NoticeHost();
        using var admin = await host.SignIn("admin", AppNotices.AdminRole);
        using var guest = host.NewClient();
        var now = DateTimeOffset.UtcNow;
        var current = await Publish(admin, Notice("Service news") with { Priority = 20 });
        var optional = await Publish(admin, Update("Optional", AppNoticeKind.OptionalUpdate, "4.1"));
        await Publish(admin, Update("Older optional release", AppNoticeKind.OptionalUpdate, "3.1") with { Priority = 100 });
        await Publish(admin, Update("Weaker requirement", AppNoticeKind.MandatoryUpdate, "2.0", "2.0") with { Priority = 1000 });
        var required = await Publish(admin, Update("Strictest requirement", AppNoticeKind.MandatoryUpdate, "3.2", "3.0"));
        await Publish(admin, Update("Windows only", AppNoticeKind.MandatoryUpdate, "5.0", "5.0") with { Platform = AppPlatform.Windows });
        await Publish(admin, Notice("Scheduled") with { StartsAtUtc = now.AddDays(1) });
        await Publish(admin, Notice("Expired") with { EndsAtUtc = now.AddDays(-1) });

        var blocked = (await guest.GetFromJsonAsync<AppNoticesResponse>(App + Android))!;
        Assert.Equal(required.Id, blocked.RequiredUpdate!.Id);
        Assert.Empty(blocked.Notices);
        var allowed = (await guest.GetFromJsonAsync<AppNoticesResponse>(App + "?platform=android&version=3.0.0"))!;
        Assert.Null(allowed.RequiredUpdate);
        Assert.Equal([current.Id, optional.Id], allowed.Notices.Select(n => n.Id));
        Assert.Equal("4.1.0.0", allowed.Notices[1].TargetVersion);
        var updated = (await guest.GetFromJsonAsync<AppNoticesResponse>(App + "?platform=Android&version=4.1"))!;
        Assert.Equal(current.Id, Assert.Single(updated.Notices).Id);
        Assert.Equal(HttpStatusCode.BadRequest, (await guest.GetAsync(App + "?platform=Android&version=99999999999.0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Admin,
            Update("Invalid", AppNoticeKind.MandatoryUpdate, "2.0", "3.0"))).StatusCode);
    }

    private static NoticePayload Notice(string title) => new(title, "A message to show at launch.");

    private static NoticePayload Update(string title, AppNoticeKind kind, string version, string? minimum = null) =>
        Notice(title) with { Kind = kind, DisplayRule = null, Platform = AppPlatform.Android,
            TargetVersion = version, MinimumSupportedVersion = minimum, ActionUrl = "https://rail.example/update" };

    private static async Task<SavedAppNotice> Publish(HttpClient admin, NoticePayload notice)
    {
        using var response = await admin.PostAsJsonAsync(Admin, notice);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<SavedAppNotice>())!;
    }

    private sealed record NoticePayload(string Title, string Message)
    {
        public AppNoticeKind Kind { get; init; } = AppNoticeKind.Announcement;
        public AppNoticeAudience Audience { get; init; } = AppNoticeAudience.Everyone;
        public AppNoticeDisplayRule? DisplayRule { get; init; } = AppNoticeDisplayRule.EveryLaunch;
        public AppPlatform? Platform { get; init; }
        public string[] TargetUserIds { get; init; } = [];
        public bool Enabled { get; init; } = true;
        public int Priority { get; init; }
        public DateTimeOffset? StartsAtUtc { get; init; }
        public DateTimeOffset? EndsAtUtc { get; init; }
        public string? ActionUrl { get; init; }
        public string? TargetVersion { get; init; }
        public string? MinimumSupportedVersion { get; init; }
    }

    internal sealed class NoticeHost(bool disableStreetRouting = false) : WebApplicationFactory<Program>
    {
        private const string Password = "Rail-notices-Test1!";
        private readonly string database = Guid.NewGuid().ToString();
        public NoticeClock Clock { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("PushNotifications:FirebaseProjectId", "");
            builder.ConfigureTestServices(services =>
            {
                services.AddLogging(logging => logging.ClearProviders());
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(Clock);
                services.PostConfigure<BearerTokenOptions>(IdentityConstants.BearerScheme,
                    options => options.BearerTokenExpiration = TimeSpan.FromHours(3));
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.AddDbContext<AppDbContext>(options => options.UseInMemoryDatabase(database));
                if (disableStreetRouting) services.RemoveAll<StreetRouting>();
            });
        }

        public HttpClient NewClient() => CreateClient(new WebApplicationFactoryClientOptions
            { BaseAddress = new Uri("https://localhost:7130"), AllowAutoRedirect = false });

        public async Task<HttpClient> SignIn(string id, string? role = null)
        {
            using var scope = Services.CreateScope();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var email = id + "@rail.example";
            var user = await users.FindByIdAsync(id);
            if (user is null)
            {
                user = new ApplicationUser { Id = id, UserName = email, Email = email, EmailConfirmed = true };
                Assert.True((await users.CreateAsync(user, Password)).Succeeded);
            }

            if (role is not null)
            {
                var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
                if (!await roles.RoleExistsAsync(role))
                    Assert.True((await roles.CreateAsync(new IdentityRole(role))).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
            }

            var client = NewClient();
            using var login = await client.PostAsJsonAsync("/api/authentication/login", new { email, password = Password });
            login.EnsureSuccessStatusCode();
            var credentials = await login.Content.ReadFromJsonAsync<JsonElement>();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                credentials.GetProperty("accessToken").GetString());
            return client;
        }
    }

    internal sealed class NoticeClock : TimeProvider
    {
        private TimeSpan offset;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + offset;
        public void Advance(TimeSpan amount) => offset += amount;
    }
}
