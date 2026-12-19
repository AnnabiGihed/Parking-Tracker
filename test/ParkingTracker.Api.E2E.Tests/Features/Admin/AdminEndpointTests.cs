using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using ParkingTracker.Api.E2E.Tests.Features.Authentication;
using ParkingTracker.Api.E2E.Tests.Features.ParkingData;
using ParkingTracker.Contracts.Features.Admin;
using ParkingTracker.Contracts.Features.Admin.AvailabilityTotals;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Api.E2E.Tests.Features.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : End-to-end tests of the admin endpoints (architecture 5.5 and 6.2) on a real database, as the role <c>pt_api</c>:
///              the policy for admins who signed in with the admin client (401 without a token, 403 for a driver, 200 for an allow-listed account, 403 at once after the account
///              leaves the list), the schedule change, the idempotent run-now (one event per request identifier), the run and
///              dataset reads, the approval and the discard of a rejected snapshot, the health of the sources and the alerts.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AdminEndpointTests
{
	#region Constants
	/// <summary>
	/// The Google subject on the allow-list.
	/// </summary>
	private const string AdminSubject = "google-admin-1";

	/// <summary>
	/// The Google subject of a driver.
	/// </summary>
	private const string DriverSubject = "google-driver-1";

	/// <summary>
	/// The route of the admin area list.
	/// </summary>
	private const string AreasRoute = "/api/v1/admin/areas";

	/// <summary>
	/// The route of the availability totals.
	/// </summary>
	private const string TotalsRoute = "/api/v1/admin/availability/totals";

	/// <summary>
	/// The count of the outbox messages of a type.
	/// </summary>
	private const string OutboxCountSql = "SELECT count(*)::int AS \"Value\" FROM \"OutboxMessages\" WHERE \"EventType\" LIKE {0}";
	#endregion

	#region Fields
	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminEndpointTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AdminEndpointTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Policy Tests
	/// <summary>
	/// Verifies that an admin route answers 401 without a token and 403 to a driver.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AdminRoute_NoTokenOrDriverToken_ShouldAnswer401Or403()
	{
		await using var harness = await StartAsync();
		var driver = await harness.SignInAsync(DriverSubject);

		var anonymous = await SendAsync(harness, HttpMethod.Get, AreasRoute, token: null);
		var forbidden = await SendAsync(harness, HttpMethod.Get, AreasRoute, driver.AccessToken);

		anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
	}

	/// <summary>
	/// Verifies that an allow-listed account reads the areas.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAreas_AllowListedAccount_ShouldAnswer200WithTheAreasAndTheirSchedules()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		var response = await SendAsync(harness, HttpMethod.Get, AreasRoute, admin.AccessToken);

		response.StatusCode.Should().Be(HttpStatusCode.OK);
		var areas = (await response.Content.ReadFromJsonAsync<AdminAreasResponse>())!;
		var region = areas.Areas.Should().ContainSingle(area => area.AreaCode == AreaCode.RegionValue).Subject;
		region.Sources.Should().NotBeEmpty();
	}

	/// <summary>
	/// Verifies that an account taken off the allow-list loses the access with the token it still holds, because the list is
	/// read again on every request.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AdminRoute_AccountRemovedFromTheList_ShouldAnswer403AtOnceWithTheSameToken()
	{
		await using var harness = await StartAsync();
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);
		(await SendAsync(harness, HttpMethod.Get, AreasRoute, admin.AccessToken)).StatusCode.Should().Be(HttpStatusCode.OK);
		var emptyList = new Dictionary<string, string?>(StringComparer.Ordinal) { ["Admin:Subjects"] = string.Empty };
		await using var restarted = new ApiFactory("Production", harness.Database.ApiConnectionString, secrets: harness.Factory.Secrets, googleIssuer: harness.Issuer, settings: emptyList);
		using var client = restarted.CreateClient();
		using var request = new HttpRequestMessage(HttpMethod.Get, AreasRoute);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);

		var response = await client.SendAsync(request);

		response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "the token still says admin, the allow-list no longer does");
	}
	#endregion

	#region Schedule Tests
	/// <summary>
	/// Verifies that a schedule change is stored, raises one event and that setting the same value again raises none.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChangeSchedule_NewValueThenTheSame_ShouldStoreItAndRaiseOneEvent()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);
		var body = new ChangeScheduleRequest("0 6 * * *", false);

		var first = await SendAsync(harness, HttpMethod.Put, "/api/v1/admin/areas/region/schedules/Daily", admin.AccessToken, body);
		var second = await SendAsync(harness, HttpMethod.Put, "/api/v1/admin/areas/region/schedules/Daily", admin.AccessToken, body);

		first.StatusCode.Should().Be(HttpStatusCode.NoContent);
		second.StatusCode.Should().Be(HttpStatusCode.NoContent);
		var areas = (await (await SendAsync(harness, HttpMethod.Get, AreasRoute, admin.AccessToken)).Content.ReadFromJsonAsync<AdminAreasResponse>())!;
		areas.Areas.Single().Schedules.Should().Contain(schedule => schedule.Job == "Daily" && schedule.Cron == "0 6 * * *" && !schedule.Enabled);
		(await CountOutboxAsync(harness, "%CoverageAreaScheduleChangedDomainEvent%")).Should().Be(1);
	}

	/// <summary>
	/// Verifies the refusals of a schedule change: a cron expression of the wrong shape, a job the area does not run and an
	/// unknown area.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChangeSchedule_BadCronOrJobOrArea_ShouldAnswer400Or404()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		var badCron = await SendAsync(harness, HttpMethod.Put, "/api/v1/admin/areas/region/schedules/Daily", admin.AccessToken, new ChangeScheduleRequest("every day", true));
		var badJob = await SendAsync(harness, HttpMethod.Put, "/api/v1/admin/areas/region/schedules/CityDocuments", admin.AccessToken, new ChangeScheduleRequest("0 6 * * *", true));
		var unknown = await SendAsync(harness, HttpMethod.Put, "/api/v1/admin/areas/nowhere/schedules/Daily", admin.AccessToken, new ChangeScheduleRequest("0 6 * * *", true));

		badCron.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		badJob.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Conflict);
		unknown.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.BadRequest);
		(await CountOutboxAsync(harness, "%CoverageAreaScheduleChangedDomainEvent%")).Should().Be(0);
	}
	#endregion

	#region Refresh Request Tests
	/// <summary>
	/// Verifies the idempotent run-now: the same request identifier twice answers 202 twice and writes one event; another
	/// identifier writes a second.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RequestRefresh_SameRequestIdTwice_ShouldWriteOneEvent()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);
		var requestId = Guid.NewGuid();

		var first = await SendAsync(harness, HttpMethod.Post, "/api/v1/admin/areas/region/refresh-requests", admin.AccessToken, new RequestRefreshRequest(requestId, "Daily"));
		var repeat = await SendAsync(harness, HttpMethod.Post, "/api/v1/admin/areas/region/refresh-requests", admin.AccessToken, new RequestRefreshRequest(requestId, "Daily"));

		first.StatusCode.Should().Be(HttpStatusCode.Accepted);
		first.Headers.Location.Should().NotBeNull();
		repeat.StatusCode.Should().Be(HttpStatusCode.Accepted);
		(await CountOutboxAsync(harness, "%RefreshRequestedDomainEvent%")).Should().Be(1);

		var other = await SendAsync(harness, HttpMethod.Post, "/api/v1/admin/areas/region/refresh-requests", admin.AccessToken, new RequestRefreshRequest(Guid.NewGuid(), "Roadworks"));

		other.StatusCode.Should().Be(HttpStatusCode.Accepted);
		(await CountOutboxAsync(harness, "%RefreshRequestedDomainEvent%")).Should().Be(2);
	}

	/// <summary>
	/// Verifies the refusals of a run-now: an unknown job name, a job the area does not run and an unknown area.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RequestRefresh_UnknownJobOrAreaOrEmptyId_ShouldBeRefusedWithoutAnEvent()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		var unknownJob = await SendAsync(harness, HttpMethod.Post, "/api/v1/admin/areas/region/refresh-requests", admin.AccessToken, new RequestRefreshRequest(Guid.NewGuid(), "Nope"));
		var wrongJob = await SendAsync(harness, HttpMethod.Post, "/api/v1/admin/areas/region/refresh-requests", admin.AccessToken, new RequestRefreshRequest(Guid.NewGuid(), "CityDocuments"));
		var unknownArea = await SendAsync(harness, HttpMethod.Post, "/api/v1/admin/areas/nowhere/refresh-requests", admin.AccessToken, new RequestRefreshRequest(Guid.NewGuid(), "Daily"));
		var emptyId = await SendAsync(harness, HttpMethod.Post, "/api/v1/admin/areas/region/refresh-requests", admin.AccessToken, new RequestRefreshRequest(Guid.Empty, "Daily"));

		unknownJob.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		wrongJob.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Conflict);
		unknownArea.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.BadRequest);
		emptyId.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		(await CountOutboxAsync(harness, "%RefreshRequestedDomainEvent%")).Should().Be(0);
	}
	#endregion

	#region Run Tests
	/// <summary>
	/// Verifies the run list, its filters and the read of one run.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshRuns_ListAndGet_ShouldAnswerTheSeededRunAndRefuseBadInput()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var runId = await SeedFailedRunAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		var list = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/refresh-runs?area=region&status=Failed", admin.AccessToken);
		var none = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/refresh-runs?area=region&status=Succeeded", admin.AccessToken);
		var one = await SendAsync(harness, HttpMethod.Get, $"/api/v1/admin/refresh-runs/{runId}", admin.AccessToken);
		var unknown = await SendAsync(harness, HttpMethod.Get, $"/api/v1/admin/refresh-runs/{Guid.NewGuid()}", admin.AccessToken);
		var badPage = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/refresh-runs?page=0", admin.AccessToken);

		list.StatusCode.Should().Be(HttpStatusCode.OK);
		var runs = (await list.Content.ReadFromJsonAsync<RefreshRunsResponse>())!;
		runs.Total.Should().Be(1);
		runs.Runs.Single().Id.Should().Be(runId);
		(await none.Content.ReadFromJsonAsync<RefreshRunsResponse>())!.Total.Should().Be(0);
		one.StatusCode.Should().Be(HttpStatusCode.OK);
		(await one.Content.ReadFromJsonAsync<RefreshRunDetailResponse>())!.Run.Id.Should().Be(runId);
		unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
		badPage.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}
	#endregion

	#region Dataset Tests
	/// <summary>
	/// Verifies that the dataset list filters by status and that an invalid enum value is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Datasets_List_ShouldFilterByStatus()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var rejectedId = await SeedRejectedSnapshotAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		var rejected = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/datasets?status=Rejected", admin.AccessToken);
		var all = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/datasets?area=region&source=Rules", admin.AccessToken);
		var bad = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/datasets?status=Nope", admin.AccessToken);

		(await rejected.Content.ReadFromJsonAsync<DatasetSnapshotsResponse>())!.Snapshots.Should().ContainSingle().Which.Id.Should().Be(rejectedId);
		(await all.Content.ReadFromJsonAsync<DatasetSnapshotsResponse>())!.Snapshots.Should().HaveCount(2);
		bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	/// <summary>
	/// Verifies that approving a rejected snapshot publishes it and supersedes the one it replaces, and that a second approval
	/// is a conflict.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Approve_RejectedSnapshot_ShouldPublishItAndRefuseASecondApproval()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var rejectedId = await SeedRejectedSnapshotAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		var approved = await SendAsync(harness, HttpMethod.Post, $"/api/v1/admin/datasets/{rejectedId}/approval", admin.AccessToken);
		var again = await SendAsync(harness, HttpMethod.Post, $"/api/v1/admin/datasets/{rejectedId}/approval", admin.AccessToken);
		var unknown = await SendAsync(harness, HttpMethod.Post, $"/api/v1/admin/datasets/{Guid.NewGuid()}/approval", admin.AccessToken);

		approved.StatusCode.Should().Be(HttpStatusCode.NoContent);
		again.StatusCode.Should().Be(HttpStatusCode.Conflict);
		unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
		var published = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/datasets?area=region&source=Rules&status=Published", admin.AccessToken);
		(await published.Content.ReadFromJsonAsync<DatasetSnapshotsResponse>())!.Snapshots.Should().ContainSingle().Which.Id.Should().Be(rejectedId);
	}

	/// <summary>
	/// Verifies that only a rejected snapshot is discarded: the rejected one is deleted, the published one is a conflict, an
	/// unknown one is not found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Discard_OnlyARejectedSnapshot_ShouldBeDeleted()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var rejectedId = await SeedRejectedSnapshotAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);
		var publishedId = await FindOtherSnapshotIdAsync(harness, admin.AccessToken, rejectedId);

		var onPublished = await SendAsync(harness, HttpMethod.Delete, $"/api/v1/admin/datasets/{publishedId}", admin.AccessToken);
		var discarded = await SendAsync(harness, HttpMethod.Delete, $"/api/v1/admin/datasets/{rejectedId}", admin.AccessToken);
		var again = await SendAsync(harness, HttpMethod.Delete, $"/api/v1/admin/datasets/{rejectedId}", admin.AccessToken);

		onPublished.StatusCode.Should().Be(HttpStatusCode.Conflict);
		discarded.StatusCode.Should().Be(HttpStatusCode.NoContent);
		again.StatusCode.Should().Be(HttpStatusCode.NotFound);
	}
	#endregion

	#region Monitoring Tests
	/// <summary>
	/// Verifies the health of the sources: the share of fetches that got an answer, and a refusal of a window out of range.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SourceHealth_ShouldAnswerTheReportAndRefuseAWindowOutOfRange()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		var report = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/sources/health?days=7", admin.AccessToken);
		var tooMany = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/sources/health?days=500", admin.AccessToken);
		var none = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/sources/health?days=0", admin.AccessToken);

		report.StatusCode.Should().Be(HttpStatusCode.OK);
		(await report.Content.ReadFromJsonAsync<SourceHealthReportResponse>())!.Days.Should().Be(7);
		tooMany.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		none.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	/// <summary>
	/// Verifies the availability totals: an admin reads the stored days with their values mapped, newest first, and the route refuses 0 and 31 days.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AvailabilityTotals_ShouldAnswerTheMappedDaysAndRefuseAWindowOutOfRange()
	{
		await using var harness = await StartAsync();
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);
		var today = DateOnly.FromDateTime(DateTime.UtcNow);
		await SeedTotalsAsync(harness, today, 12, 9, 4);

		var report = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/availability/totals?days=2", admin.AccessToken);
		var tooMany = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/availability/totals?days=31", admin.AccessToken);
		var none = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/availability/totals?days=0", admin.AccessToken);

		report.StatusCode.Should().Be(HttpStatusCode.OK);
		var body = (await report.Content.ReadFromJsonAsync<AvailabilityTotalsResponse>())!;
		body.Days.Should().Be(2);
		body.Totals.Should().ContainSingle().Which.Should().Match<AvailabilityDailyTotalResponse>(total => total.EventsReceived == 12 && total.EventsCounted == 9 && total.SegmentsPublished == 4);
		tooMany.StatusCode.Should().Be(HttpStatusCode.BadRequest);
		none.StatusCode.Should().Be(HttpStatusCode.BadRequest);
	}

	/// <summary>
	/// Verifies that the availability totals are answered 401 without a token and 403 to a driver.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AvailabilityTotals_NoTokenOrDriverToken_ShouldAnswer401Or403()
	{
		await using var harness = await StartAsync();
		var driver = await harness.SignInAsync(DriverSubject);

		var anonymous = await SendAsync(harness, HttpMethod.Get, TotalsRoute, token: null);
		var forbidden = await SendAsync(harness, HttpMethod.Get, TotalsRoute, driver.AccessToken);

		anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
		forbidden.StatusCode.Should().Be(HttpStatusCode.Forbidden);
	}

	/// <summary>
	/// Verifies the alerts: a failed run and a rejected snapshot are listed, and the rejected snapshot leaves the list once it
	/// is discarded.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Alerts_FailedRunAndRejectedSnapshot_ShouldBeListedUntilTheSnapshotIsDiscarded()
	{
		await using var harness = await StartAsync();
		await SeedRegionAsync(harness);
		var runId = await SeedFailedRunAsync(harness);
		var rejectedId = await SeedRejectedSnapshotAsync(harness);
		var admin = await harness.SignInAsync(AdminSubject, TestGoogleIssuer.AdminAudience);

		var before = (await (await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/alerts", admin.AccessToken)).Content.ReadFromJsonAsync<AdminAlertsResponse>())!;
		_ = await SendAsync(harness, HttpMethod.Delete, $"/api/v1/admin/datasets/{rejectedId}", admin.AccessToken);
		var after = (await (await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/alerts", admin.AccessToken)).Content.ReadFromJsonAsync<AdminAlertsResponse>())!;

		before.Alerts.Should().Contain(alert => alert.Reference == runId);
		before.Alerts.Should().Contain(alert => alert.Reference == rejectedId);
		after.Alerts.Should().NotContain(alert => alert.Reference == rejectedId);
		after.Alerts.Should().Contain(alert => alert.Reference == runId);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Stores the totals of one day.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="day">The day.</param>
	/// <param name="received">The events received.</param>
	/// <param name="counted">The events counted.</param>
	/// <param name="published">The segments published.</param>
	/// <returns>A task that completes when the row is stored.</returns>
	private static async Task SeedTotalsAsync(SignInHarness harness, DateOnly day, int received, int counted, int published)
	{
		using var context = harness.OpenContext();
		_ = await context.Database.ExecuteSqlAsync($"INSERT INTO availability_daily_totals (day, events_received, events_counted, segments_published) VALUES ({day}, {received}, {counted}, {published})").ConfigureAwait(false);
	}

	/// <summary>
	/// Starts the host with the admin subject on the allow-list.
	/// </summary>
	/// <returns>The harness.</returns>
	private Task<SignInHarness> StartAsync()
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal) { ["Admin:Subjects"] = AdminSubject };
		return SignInHarness.StartAsync(server, settings: settings);
	}

	/// <summary>
	/// Sends a request, with a bearer token when there is one and a JSON body when there is one.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="method">The method.</param>
	/// <param name="route">The route.</param>
	/// <param name="token">The access token, or <see langword="null"/>.</param>
	/// <param name="body">The body, or <see langword="null"/>.</param>
	/// <returns>The response.</returns>
	private static async Task<HttpResponseMessage> SendAsync(SignInHarness harness, HttpMethod method, string route, string? token, object? body = null)
	{
		using var request = new HttpRequestMessage(method, route);
		if (token is not null)
		{
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
		}

		if (body is not null)
		{
			request.Content = JsonContent.Create(body);
		}

		return await harness.Client.SendAsync(request).ConfigureAwait(false);
	}

	/// <summary>
	/// Publishes a rules snapshot for the region, which creates the area.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>A task that completes when the area is stored.</returns>
	private static async Task SeedRegionAsync(SignInHarness harness)
	{
		var seeder = new ParkingDataSeeder(harness.Database.OwnerConnectionString);
		await using (seeder.ConfigureAwait(false))
		{
			await seeder.PublishRulesAsync(DateTimeOffset.UtcNow).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Stores a rejected rules snapshot for the region.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The identifier of the snapshot.</returns>
	private static async Task<Guid> SeedRejectedSnapshotAsync(SignInHarness harness)
	{
		var snapshot = DatasetSnapshot.Stage(AreaCode.Region, SourceKind.Rules, ContentHash.Compute(Guid.NewGuid().ToByteArray()), 3, DateTimeOffset.UtcNow).Value;
		snapshot.Reject(FailureCode.GuardRejected).IsSuccess.Should().BeTrue();
		var context = harness.OpenContext();
		await using (context.ConfigureAwait(false))
		{
			_ = context.Set<DatasetSnapshot>().Add(snapshot);
			_ = await context.SaveChangesAsync().ConfigureAwait(false);
		}

		return snapshot.Id.Value;
	}

	/// <summary>
	/// Stores a failed manual run of the daily job of the region.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <returns>The identifier of the run.</returns>
	private static async Task<Guid> SeedFailedRunAsync(SignInHarness harness)
	{
		var run = RefreshRun.Start(AreaCode.Region, RefreshJob.Daily, RunTrigger.Manual, DateOnly.FromDateTime(DateTime.UtcNow), TimeProvider.System).Value;
		run.Fail(FailureCode.SourceMissing, TimeProvider.System).IsSuccess.Should().BeTrue();
		var context = harness.OpenContext();
		await using (context.ConfigureAwait(false))
		{
			_ = context.Set<RefreshRun>().Add(run);
			_ = await context.SaveChangesAsync().ConfigureAwait(false);
		}

		return run.Id.Value;
	}

	/// <summary>
	/// Reads the identifier of the rules snapshot of the region that the seed published, which is not the rejected one.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="token">The access token of an admin.</param>
	/// <param name="rejectedId">The identifier of the rejected snapshot.</param>
	/// <returns>The identifier.</returns>
	private static async Task<Guid> FindOtherSnapshotIdAsync(SignInHarness harness, string token, Guid rejectedId)
	{
		var response = await SendAsync(harness, HttpMethod.Get, "/api/v1/admin/datasets?area=region&source=Rules", token).ConfigureAwait(false);
		return (await response.Content.ReadFromJsonAsync<DatasetSnapshotsResponse>().ConfigureAwait(false))!.Snapshots.Single(snapshot => snapshot.Id != rejectedId).Id;
	}

	/// <summary>
	/// Counts the outbox messages whose event type matches a pattern.
	/// </summary>
	/// <param name="harness">The harness.</param>
	/// <param name="pattern">The SQL <c>LIKE</c> pattern.</param>
	/// <returns>The count.</returns>
	private static async Task<int> CountOutboxAsync(SignInHarness harness, string pattern)
	{
		var context = harness.OpenContext();
		await using (context.ConfigureAwait(false))
		{
			return await context.Database.SqlQueryRaw<int>(OutboxCountSql, pattern).SingleAsync().ConfigureAwait(false);
		}
	}
	#endregion
}
