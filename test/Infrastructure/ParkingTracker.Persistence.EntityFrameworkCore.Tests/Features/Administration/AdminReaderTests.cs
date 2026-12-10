using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.Aggregates;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Administration;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.RefreshRuns;
using ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Shared.Database;
using ParkingTracker.Testing.PostgreSql;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Tests.Features.Administration;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tests for <see cref="AdminReader"/> on a migrated PostGIS database: the run list filters by area and status and
///              pages with the total; one run comes with its fetches in the order they were made and an unknown run is null; the
///              fetch samples carry the outcome and the duration in milliseconds; a failed run is an open problem until a later
///              run of the same job succeeds; and the dataset list filters by status, newest first, up to the limit.
/// </summary>
[Collection(PostgisServerGroup.Name)]
public sealed class AdminReaderTests
{
	#region Fields
	/// <summary>
	/// The date the stored runs refresh the data for.
	/// </summary>
	private static readonly DateOnly RunDate = new(2026, 12, 2);

	/// <summary>
	/// The shared server.
	/// </summary>
	private readonly PostgisServer server;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminReaderTests"/> class.
	/// </summary>
	/// <param name="server">The shared server.</param>
	public AdminReaderTests(PostgisServer server)
	{
		this.server = server;
	}
	#endregion

	#region Run Tests
	/// <summary>
	/// Verifies the run list: the filters by area and status, the newest run first, and the paging with the total.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ListRuns_ShouldFilterByAreaAndStatusAndPage()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var older = await SaveRunAsync(connection, AreaCode.Region, TimeSpan.Zero, failed: true);
		var newer = await SaveRunAsync(connection, AreaCode.Region, TimeSpan.FromHours(1), failed: false);
		var other = await SaveRunAsync(connection, AreaCode.Create("bruxelles").Value, TimeSpan.FromHours(2), failed: true);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var reader = new AdminReader(context);

		var all = await reader.ListRunsAsync(new RunFilter(null, null, null, null, 1, 2));
		var failedRegion = await reader.ListRunsAsync(new RunFilter(AreaCode.Region, RunStatus.Failed, null, null, 1, 10));
		var secondPage = await reader.ListRunsAsync(new RunFilter(null, null, null, null, 2, 2));

		all.Total.Should().Be(3);
		all.Items.Select(run => run.Id).Should().Equal(other, newer);
		failedRegion.Items.Should().ContainSingle().Which.Id.Should().Be(older);
		secondPage.Items.Select(run => run.Id).Should().Equal(older);
	}

	/// <summary>
	/// Verifies that one run comes with its fetches and that an unknown run is null.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task FindRun_ShouldReturnTheRunWithItsFetchesOrNull()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var runId = await SaveRunAsync(connection, AreaCode.Region, TimeSpan.Zero, failed: true);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var reader = new AdminReader(context);

		var found = await reader.FindRunAsync(runId);
		var missing = await reader.FindRunAsync(Guid.NewGuid());

		found!.Run.Status.Should().Be(RunStatus.Failed);
		found.Fetches.Should().ContainSingle().Which.Source.Should().Be(SourceKind.Rules);
		missing.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the fetch samples hold the outcome and the duration of each fetch of the runs since a moment.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ListFetchSamples_ShouldCarryTheOutcomeAndTheDuration()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		_ = await SaveRunAsync(connection, AreaCode.Region, TimeSpan.Zero, failed: true);
		_ = await SaveRunAsync(connection, AreaCode.Region, TimeSpan.FromHours(1), failed: false);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var reader = new AdminReader(context);

		var samples = await reader.ListFetchSamplesAsync(ParkingDataTestSupport.Start.UtcDateTime.AddDays(-1));
		var none = await reader.ListFetchSamplesAsync(ParkingDataTestSupport.Start.UtcDateTime.AddDays(1));

		samples.Should().HaveCount(2);
		samples.Should().Contain(sample => sample.Succeeded && sample.DurationMs == 1500);
		samples.Should().Contain(sample => !sample.Succeeded && sample.DurationMs == 1500);
		none.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a failed run is listed until a later run of the same area and job succeeds, and that another area is
	/// not affected by that success.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ListFailedRunsWithoutLaterSuccess_ShouldDropARunOnceALaterRunSucceeded()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var recovered = await SaveRunAsync(connection, AreaCode.Region, TimeSpan.Zero, failed: true);
		_ = await SaveRunAsync(connection, AreaCode.Region, TimeSpan.FromHours(1), failed: false);
		var open = await SaveRunAsync(connection, AreaCode.Create("bruxelles").Value, TimeSpan.FromHours(2), failed: true);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var reader = new AdminReader(context);

		var runs = await reader.ListFailedRunsWithoutLaterSuccessAsync(ParkingDataTestSupport.Start.UtcDateTime.AddDays(-1));

		runs.Select(run => run.Id).Should().Equal(open);
		runs.Select(run => run.Id).Should().NotContain(recovered);
	}
	#endregion

	#region Municipal Run Tests
	/// <summary>
	/// Verifies that the set is complete when every municipality with an enabled daily schedule has a succeeded daily run for the date.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AreAllMunicipalDailyRunsSucceeded_WhenEveryMunicipalityHasASucceededRun_ShouldBeTrue()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await SaveMunicipalitiesAsync(connection, ("anderlecht", true), ("bruxelles", true));
		_ = await SaveRunAsync(connection, AreaCode.Create("anderlecht").Value, TimeSpan.Zero, failed: false);
		_ = await SaveRunAsync(connection, AreaCode.Create("bruxelles").Value, TimeSpan.FromHours(1), failed: false);
		using var context = ParkingDataTestSupport.CreateContext(connection);

		var complete = await new AdminReader(context).AreAllMunicipalDailyRunsSucceededAsync(RunDate);

		complete.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the set is incomplete when one municipality has no run, or a run of another date.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AreAllMunicipalDailyRunsSucceeded_WhenOneMunicipalityHasNoRunForTheDate_ShouldBeFalse()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await SaveMunicipalitiesAsync(connection, ("anderlecht", true), ("bruxelles", true));
		_ = await SaveRunAsync(connection, AreaCode.Create("anderlecht").Value, TimeSpan.Zero, failed: false);
		using var context = ParkingDataTestSupport.CreateContext(connection);
		var reader = new AdminReader(context);

		(await reader.AreAllMunicipalDailyRunsSucceededAsync(RunDate)).Should().BeFalse();
		(await reader.AreAllMunicipalDailyRunsSucceededAsync(RunDate.AddDays(1))).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a municipality whose only run failed keeps the set incomplete.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AreAllMunicipalDailyRunsSucceeded_WhenOneRunFailed_ShouldBeFalse()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await SaveMunicipalitiesAsync(connection, ("anderlecht", true), ("bruxelles", true));
		_ = await SaveRunAsync(connection, AreaCode.Create("anderlecht").Value, TimeSpan.Zero, failed: false);
		_ = await SaveRunAsync(connection, AreaCode.Create("bruxelles").Value, TimeSpan.FromHours(1), failed: true);
		using var context = ParkingDataTestSupport.CreateContext(connection);

		var complete = await new AdminReader(context).AreAllMunicipalDailyRunsSucceededAsync(RunDate);

		complete.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a municipality whose daily schedule is disabled is not waited for.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AreAllMunicipalDailyRunsSucceeded_WhenAMunicipalityIsDisabled_ShouldIgnoreIt()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		await SaveMunicipalitiesAsync(connection, ("anderlecht", true), ("bruxelles", false));
		_ = await SaveRunAsync(connection, AreaCode.Create("anderlecht").Value, TimeSpan.Zero, failed: false);
		using var context = ParkingDataTestSupport.CreateContext(connection);

		var complete = await new AdminReader(context).AreAllMunicipalDailyRunsSucceededAsync(RunDate);

		complete.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a database without an enabled municipality is not a complete set.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AreAllMunicipalDailyRunsSucceeded_WithoutAnyEnabledMunicipality_ShouldBeFalse()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		using var context = ParkingDataTestSupport.CreateContext(connection);

		var complete = await new AdminReader(context).AreAllMunicipalDailyRunsSucceededAsync(RunDate);

		complete.Should().BeFalse();
	}
	#endregion

	#region Dataset Tests
	/// <summary>
	/// Verifies that the dataset list filters by status and honours the limit, newest first.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ListDatasets_ShouldFilterByStatusAndHonourTheLimit()
	{
		var connection = await ParkingDataTestSupport.CreateMigratedDatabaseAsync(server);
		var staged = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Rules, 1, AreaCode.Region);
		var rejected = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.CarParks, 2, AreaCode.Region);
		using (var change = ParkingDataTestSupport.CreateContext(connection))
		{
			var loaded = await change.Set<DatasetSnapshot>().FindAsync(rejected.Id);
			_ = loaded!.Reject(FailureCode.GuardRejected);
			_ = await change.SaveChangesAsync();
		}

		using var context = ParkingDataTestSupport.CreateContext(connection);
		var reader = new AdminReader(context);

		var onlyRejected = await reader.ListDatasetsAsync(new DatasetFilter(null, null, SnapshotStatus.Rejected), 10);
		var limited = await reader.ListDatasetsAsync(new DatasetFilter(AreaCode.Region, null, null), 1);

		onlyRejected.Should().ContainSingle().Which.RejectionCode.Should().Be(FailureCode.GuardRejected.Value);
		onlyRejected.Single().Id.Should().Be(rejected.Id.Value);
		limited.Should().HaveCount(1);
		staged.Id.Should().NotBe(rejected.Id);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Stores municipalities, each with a daily schedule that is enabled or not.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="municipalities">The area codes and whether the daily schedule is enabled.</param>
	/// <returns>A task that completes when the areas are saved.</returns>
	private static async Task SaveMunicipalitiesAsync(string connection, params (string Code, bool Enabled)[] municipalities)
	{
		using var context = ParkingDataTestSupport.CreateContext(connection);
		foreach (var (code, enabled) in municipalities)
		{
			var area = CoverageArea.Create(AreaCode.Create(code).Value, AreaKind.Municipality).Value;
			_ = area.ChangeSchedule(RefreshJob.Daily, RefreshSchedule.Create("50 2 * * *", enabled).Value, ParkingDataTestSupport.Start);
			_ = context.Set<CoverageArea>().Add(area);
		}

		_ = await context.SaveChangesAsync().ConfigureAwait(false);
	}

	/// <summary>
	/// Stores a run that started after the start of the tests, with one rules fetch that took 1.5 seconds.
	/// </summary>
	/// <param name="connection">The connection string.</param>
	/// <param name="area">The area of the run.</param>
	/// <param name="startsAfter">How long after the start of the tests the run started.</param>
	/// <param name="failed">Whether the run failed, with a failed fetch, or succeeded, with a published one.</param>
	/// <returns>The identifier of the run.</returns>
	private static async Task<Guid> SaveRunAsync(string connection, AreaCode area, TimeSpan startsAfter, bool failed)
	{
		var clock = new ParkingDataTestSupport.StillClock();
		clock.Advance(startsAfter);
		var run = RefreshRun.Start(area, RefreshJob.Daily, RunTrigger.Scheduled, RunDate, clock).Value;
		var fetchStartedAt = ParkingDataTestSupport.Start + startsAfter;
		clock.Advance(TimeSpan.FromMilliseconds(1500));
		if (failed)
		{
			var failure = SourceFetchReport.Failed(SourceKind.Rules, FetchVolume.None, FailureCode.SourceMissing, "gone");
			_ = run.RecordFetch(failure, fetchStartedAt, clock);
			_ = run.Complete([SourceKind.Rules], clock);
		}
		else
		{
			var snapshot = await ParkingDataTestSupport.SaveStagedSnapshotAsync(connection, SourceKind.Rules, (byte)(startsAfter.TotalMinutes + 10), area).ConfigureAwait(false);
			_ = run.RecordFetch(SourceFetchReport.Published(SourceKind.Rules, snapshot.Id, FetchVolume.Create(1, 1, 1).Value), fetchStartedAt, clock);
			_ = run.Complete([SourceKind.Rules], clock);
		}

		using var context = ParkingDataTestSupport.CreateContext(connection);
		await new RefreshRunRepository(context).AddAsync(run).ConfigureAwait(false);
		_ = await context.SaveChangesAsync().ConfigureAwait(false);
		return run.Id.Value;
	}
	#endregion
}
