using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rail.Api.Controllers;
using Rail.Api.Models;
using Rail.Api.Services;
using Xunit;

namespace Rail.Tests.Api;

public sealed class FeedbackTests
{
    private const string Feedback = "/api/feedback";
    private const string Inbox = "/api/admin/feedback";

    [Fact]
    public async Task GuestLoginReportRequiresPrivateReceiptAndLeavesNewInboxAfterBeingRead()
    {
        await using var host = new AppNoticesTests.NoticeHost();
        using var guest = host.NewClient();
        using var admin = await host.SignIn("feedback-admin", AppNotices.AdminRole);
        using var rider = await host.SignIn("feedback-rider");
        var report = new SubmitFeedback(Guid.NewGuid(), Guid.NewGuid(), null, "bug", "account",
            "The reset email did not arrive.", new() { ["screen"] = "بازیابی رمز عبور" });
        var reportPath = $"{Inbox}/{report.Id}";
        var lookup = new GuestFeedbackLookup(report.Id, report.GuestCode!.Value);

        Assert.Equal(HttpStatusCode.Created, (await guest.PostAsJsonAsync(Feedback, report)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await guest.PostAsJsonAsync(Feedback, report)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,
            (await guest.PostAsJsonAsync(Feedback, report with { GuestCode = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(reportPath)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await rider.GetAsync(reportPath)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await guest.PostAsJsonAsync(Feedback + "/guest", lookup with { Code = Guid.NewGuid() })).StatusCode);

        var pending = (await admin.GetFromJsonAsync<FeedbackPage<FeedbackSummary>>(Inbox))!;
        Assert.Equal(report.Id, Assert.Single(pending.Items).Id);
        var detail = (await admin.GetFromJsonAsync<AdminFeedbackDetails>(reportPath))!;
        Assert.True(detail.IsGuest);
        Assert.Equal("بازیابی رمز عبور", detail.Report.Context["screen"]);
        Assert.Null(detail.Report.ReadAtUtc);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsync(reportPath + "/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsync(reportPath + "/read", null)).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<FeedbackPage<FeedbackSummary>>(Inbox))!.Items);
        Assert.Equal(report.Id, Assert.Single((await admin.GetFromJsonAsync<FeedbackPage<FeedbackSummary>>(Inbox + "?status=read"))!.Items).Id);

        var reply = new WriteFeedbackReply(Guid.NewGuid(), "Please try requesting a new code.");
        Assert.Equal(HttpStatusCode.Forbidden, (await rider.PostAsJsonAsync(reportPath + "/replies", reply)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync(reportPath + "/replies", reply)).StatusCode);
        using var tracked = await guest.PostAsJsonAsync(Feedback + "/guest", lookup);
        var trackedReport = (await tracked.Content.ReadFromJsonAsync<FeedbackDetails>())!;
        Assert.NotNull(trackedReport.ReadAtUtc);
        Assert.Equal(reply.Message, Assert.Single(trackedReport.Replies).Message);
    }

    [Fact]
    public async Task SignedInReportsSupportEveryInformationAreaAndOnlyTheOwnerCanSeeReplies()
    {
        await using var host = new AppNoticesTests.NoticeHost();
        using var owner = await host.SignIn("feedback-owner");
        using var other = await host.SignIn("feedback-other");
        using var admin = await host.SignIn("feedback-admin", AppNotices.AdminRole);
        var report = new SubmitFeedback(Guid.NewGuid(), null, null, "information", null, "This information is outdated.", []);

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync(Feedback, report)).StatusCode);
        foreach (var area in new[] { "station", "network", "timetable", "trip", "map", "notice", "fare", "other" })
        {
            report = report with { Id = Guid.NewGuid(), Area = area };
            Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync(Feedback, report)).StatusCode);
        }
        var reportPath = $"{Inbox}/{report.Id}";
        var detail = (await admin.GetFromJsonAsync<AdminFeedbackDetails>(reportPath))!;
        Assert.False(detail.IsGuest);
        Assert.Equal("feedback-owner", detail.Reporter!.Id);
        Assert.Equal("feedback-owner@rail.example", detail.Reporter.Email);

        var reply = new WriteFeedbackReply(Guid.NewGuid(), "Thank you. We corrected the information.");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PostAsJsonAsync(reportPath + "/replies", reply)).StatusCode);
        var mine = $"{Feedback}/mine/{report.Id}";
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(mine)).StatusCode);
        var ownerView = (await owner.GetFromJsonAsync<FeedbackDetails>(mine))!;
        Assert.Equal(reply.Message, Assert.Single(ownerView.Replies).Message);
        Assert.Equal(8, (await owner.GetFromJsonAsync<FeedbackPage<FeedbackSummary>>(Feedback + "/mine"))!.Items.Length);
    }

    [Fact]
    public async Task TripReportKeepsItsReplayLinkAndOnlyAdministratorsCanUseTheOriginalReferenceTime()
    {
        await using var host = new AppNoticesTests.NoticeHost(disableStreetRouting: true);
        using var guest = host.NewClient();
        using var admin = await host.SignIn("feedback-admin", AppNotices.AdminRole);
        using var rider = await host.SignIn("feedback-rider");
        using (var scope = host.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Holidays.Add(new Holiday { Date = new DateOnly(2020, 1, 1), LastAccessed = host.Clock.GetUtcNow() });
            await db.SaveChangesAsync();
        }

        const string reference = "2020-01-01T10:00:00";
        const string travel = "2020-01-01T12:00:00";
        const string route = "/api/navigation/walking-journeys?fromLongitude=51.4&fromLatitude=35.7&toLongitude=51.41&toLatitude=35.71";
        var link = $"/trip/new?from=51.4%2C35.7&to=51.41%2C35.71&dateTime={travel}&replayAsOf={reference}";
        var report = new SubmitFeedback(Guid.NewGuid(), null, null, "information", "trip",
            "The walking route looked wrong.", new() { ["tripReplay"] = link });
        Assert.Equal(HttpStatusCode.Created, (await rider.PostAsJsonAsync(Feedback, report)).StatusCode);
        var detail = (await admin.GetFromJsonAsync<AdminFeedbackDetails>($"{Inbox}/{report.Id}"))!;
        Assert.Equal(link, detail.Report.Context["tripReplay"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await rider.PostAsJsonAsync(Feedback,
            report with { Id = Guid.NewGuid(), Area = "station" })).StatusCode);

        var plannedTrip = route + "&dateTime=" + travel;
        using var ordinary = await admin.GetAsync(plannedTrip);
        Assert.Equal(HttpStatusCode.BadRequest, ordinary.StatusCode);
        var problem = await ordinary.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("past-trip-time", problem.GetProperty("code").GetString());
        var replay = plannedTrip + "&replayAsOf=" + reference;
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(replay)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await rider.GetAsync(replay)).StatusCode);
        var result = (await admin.GetFromJsonAsync<WalkingJourneyResult>(replay))!;
        Assert.Equal(new DateTime(2020, 1, 1, 10, 0, 0), result.RequestedAtLocal);
        Assert.Equal(new DateTime(2020, 1, 1, 12, 0, 0), result.RequestedTimeLocal);
        Assert.True(result.WalkOnly);
    }
}
