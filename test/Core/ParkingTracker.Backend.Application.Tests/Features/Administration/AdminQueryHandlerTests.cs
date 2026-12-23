using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Administration.Abstractions;
using ParkingTracker.Backend.Application.Features.Administration.Models;
using ParkingTracker.Backend.Application.Features.Administration.Queries.AreAllMunicipalRunsSucceeded;
using ParkingTracker.Backend.Application.Features.Administration.Queries.GetAdminAreas;
using ParkingTracker.Backend.Application.Features.Administration.Queries.GetAlerts;
using ParkingTracker.Backend.Application.Features.Administration.Queries.GetRefreshRun;
using ParkingTracker.Backend.Application.Features.Administration.Queries.GetSourceHealth;
using ParkingTracker.Backend.Application.Features.Administration.Queries.ListDatasets;
using ParkingTracker.Backend.Application.Features.Administration.Queries.ListRefreshRuns;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.Administration;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the six admin query handlers with the ports replaced: the area list carries the schedules and a
///              freshness entry per required source; the run and dataset lists reject an invalid area code and pass a valid filter
///              on; one run is found or not found; the source health groups the fetches per source with the share of successes
///              and the median duration; and the alerts gather the sources that are not Fresh, the failed runs and the rejected
///              snapshots.
/// </summary>
public sealed class AdminQueryHandlerTests
{
	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas = Substitute.For<ICoverageAreaRepository>();

	/// <summary>
	/// The admin reader.
	/// </summary>
	private readonly IAdminReader reader = Substitute.For<IAdminReader>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
	#endregion

	#region Area Tests
	/// <summary>
	/// Verifies that the area list carries the schedules in job order and a freshness entry per required source, Missing when
	/// nothing was published.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAdminAreas_ShouldListSchedulesAndAFreshnessEntryPerRequiredSource()
	{
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<CoverageArea>>([CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value]));
		var handler = new GetAdminAreasQueryHandler(areas, clock);

		var result = await handler.Handle(new GetAdminAreasQuery(), CancellationToken.None);

		var area = result.Value.Should().ContainSingle().Subject;
		area.AreaCode.Should().Be(AreaCode.RegionValue);
		area.Schedules.Select(schedule => schedule.Job).Should().BeInAscendingOrder();
		area.Sources.Should().NotBeEmpty().And.OnlyContain(entry => entry.Status != FreshnessStatus.Fresh);
	}
	#endregion

	#region List Tests
	/// <summary>
	/// Verifies that the run list and the dataset list refuse an invalid area code without reading, and read with the filter
	/// otherwise.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ListRunsAndDatasets_InvalidAreaCode_ShouldFailWithoutReading()
	{
		var runs = new ListRefreshRunsQueryHandler(reader);
		var datasets = new ListDatasetsQueryHandler(reader);

		var badRuns = await runs.Handle(new ListRefreshRunsQuery("not an area!", null, null, null), CancellationToken.None);
		var badDatasets = await datasets.Handle(new ListDatasetsQuery("not an area!", null, null), CancellationToken.None);

		badRuns.IsFailure.Should().BeTrue();
		badDatasets.IsFailure.Should().BeTrue();
		await reader.DidNotReceiveWithAnyArgs().ListRunsAsync(default!, default);
		await reader.DidNotReceiveWithAnyArgs().ListDatasetsAsync(default!, default, default);
	}

	/// <summary>
	/// Verifies that a valid filter reaches the reader and its answer is returned unchanged.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ListRunsAndDatasets_ValidFilter_ShouldPassItOn()
	{
		var page = new PagedResult<RunSummary>([], 2, 50, 51);
		_ = reader.ListRunsAsync(Arg.Any<RunFilter>(), Arg.Any<CancellationToken>()).Returns(page);
		_ = reader.ListDatasetsAsync(Arg.Any<DatasetFilter>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DatasetSummary>>([]));

		var runs = await new ListRefreshRunsQueryHandler(reader).Handle(new ListRefreshRunsQuery("region", RunStatus.Failed, null, null, 2), CancellationToken.None);
		var datasets = await new ListDatasetsQueryHandler(reader).Handle(new ListDatasetsQuery("region", SourceKind.Rules, SnapshotStatus.Rejected), CancellationToken.None);

		runs.Value.Should().BeSameAs(page);
		datasets.IsSuccess.Should().BeTrue();
		await reader.Received(1).ListRunsAsync(Arg.Is<RunFilter>(filter => filter.Area == AreaCode.Region && filter.Status == RunStatus.Failed && filter.Page == 2), Arg.Any<CancellationToken>());
		await reader.Received(1).ListDatasetsAsync(Arg.Is<DatasetFilter>(filter => filter.Source == SourceKind.Rules && filter.Status == SnapshotStatus.Rejected), Arg.Any<int>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that one run is returned when it exists and is not found otherwise.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetRefreshRun_ShouldFindTheRunOrAnswerNotFound()
	{
		var found = NewRun(RunStatus.Failed, clock.GetUtcNow().UtcDateTime);
		_ = reader.FindRunAsync(found.Id, Arg.Any<CancellationToken>()).Returns(new RunDetail(found, []));
		var handler = new GetRefreshRunQueryHandler(reader);

		var hit = await handler.Handle(new GetRefreshRunQuery(found.Id), CancellationToken.None);
		var miss = await handler.Handle(new GetRefreshRunQuery(Guid.NewGuid()), CancellationToken.None);

		hit.Value.Run.Should().Be(found);
		miss.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
	}
	#endregion

	#region Source Health Tests
	/// <summary>
	/// Verifies the grouping per source: the count, the share of successes and the median duration, for an odd and an even count.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetSourceHealth_ShouldGroupBySourceWithSuccessRateAndMedian()
	{
		_ = reader.ListFetchSamplesAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<SourceFetchSample>>(
		[
			new SourceFetchSample(SourceKind.Rules, true, 100),
			new SourceFetchSample(SourceKind.Rules, true, 300),
			new SourceFetchSample(SourceKind.Rules, false, 200),
			new SourceFetchSample(SourceKind.Works, true, 10),
			new SourceFetchSample(SourceKind.Works, false, 20),
		]));
		var handler = new GetSourceHealthQueryHandler(reader, clock);

		var result = await handler.Handle(new GetSourceHealthQuery(7), CancellationToken.None);

		result.Value.Should().HaveCount(2);
		var rules = result.Value.Single(entry => entry.Source == SourceKind.Rules);
		rules.Fetches.Should().Be(3);
		rules.SuccessRate.Should().BeApproximately(2d / 3d, 1e-9);
		rules.MedianDurationMs.Should().Be(200);
		var works = result.Value.Single(entry => entry.Source == SourceKind.Works);
		works.SuccessRate.Should().Be(0.5);
		works.MedianDurationMs.Should().Be(15);
		await reader.Received(1).ListFetchSamplesAsync(clock.GetUtcNow().UtcDateTime.AddDays(-7), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Alert Tests
	/// <summary>
	/// Verifies that the alerts gather the sources of an area that are not Fresh, the failed runs without a later success and
	/// the rejected snapshots, each with the reference an admin needs to act on.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAlerts_ShouldGatherStaleSourcesFailedRunsAndRejectedSnapshots()
	{
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<CoverageArea>>([CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value]));
		var failed = NewRun(RunStatus.Failed, clock.GetUtcNow().UtcDateTime.AddHours(-2));
		_ = reader.ListFailedRunsWithoutLaterSuccessAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RunSummary>>([failed]));
		var rejected = new DatasetSummary(Guid.NewGuid(), "region", SourceKind.Rules, SnapshotStatus.Rejected, 5, clock.GetUtcNow().UtcDateTime, "Refresh.GuardRejected");
		_ = reader.ListDatasetsAsync(Arg.Is<DatasetFilter>(filter => filter.Status == SnapshotStatus.Rejected), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DatasetSummary>>([rejected]));
		var handler = new GetAlertsQueryHandler(areas, reader, clock);

		var result = await handler.Handle(new GetAlertsQuery(), CancellationToken.None);

		result.Value.Should().Contain(alert => alert.Kind == AlertKind.SourceNotFresh && alert.AreaCode == "region");
		result.Value.Should().Contain(alert => alert.Kind == AlertKind.RunFailed && alert.Reference == failed.Id);
		result.Value.Should().Contain(alert => alert.Kind == AlertKind.SnapshotRejected && alert.Reference == rejected.Id);
		await reader.Received(1).ListFailedRunsWithoutLaterSuccessAsync(clock.GetUtcNow().UtcDateTime - GetAlertsQueryHandler.RunWindow, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a job which failed several times gives one alert, for its latest run, and that another job and another area keep
	/// their own.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetAlerts_JobThatFailedTwice_ShouldListTheLatestRunPerAreaAndJob()
	{
		_ = areas.ListAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<CoverageArea>>([]));
		var latest = NewRun(RunStatus.Failed, clock.GetUtcNow().UtcDateTime.AddDays(-1));
		var earlier = NewRun(RunStatus.Failed, clock.GetUtcNow().UtcDateTime.AddDays(-2));
		var otherJob = latest with { Id = Guid.NewGuid(), Job = RefreshJob.CitySectors };
		var otherArea = latest with { Id = Guid.NewGuid(), AreaCode = "bruxelles" };
		_ = reader.ListFailedRunsWithoutLaterSuccessAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<RunSummary>>([latest, otherJob, otherArea, earlier]));
		_ = reader.ListDatasetsAsync(Arg.Any<DatasetFilter>(), Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DatasetSummary>>([]));
		var handler = new GetAlertsQueryHandler(areas, reader, clock);

		var result = await handler.Handle(new GetAlertsQuery(), CancellationToken.None);

		result.Value.Select(alert => alert.Reference).Should().BeEquivalentTo(new Guid?[] { latest.Id, otherJob.Id, otherArea.Id });
	}

	/// <summary>
	/// Verifies that a failed run stays listed longer than the month between two runs of a monthly job.
	/// </summary>
	[Fact]
	public void RunWindow_ShouldBeLongerThanAMonth()
	{
		GetAlertsQueryHandler.RunWindow.Should().BeGreaterThan(TimeSpan.FromDays(31));
	}
	#endregion

	#region Municipal Run Tests
	/// <summary>
	/// Verifies that the answer of the reader for the date, whichever it is, is the answer of the query.
	/// </summary>
	/// <param name="complete">What the reader answers.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AreAllMunicipalRunsSucceeded_ShouldAnswerWhatTheReaderAnswersForTheDate(bool complete)
	{
		var date = new DateOnly(2026, 12, 5);
		_ = reader.AreAllMunicipalDailyRunsSucceededAsync(date, Arg.Any<CancellationToken>()).Returns(Task.FromResult(complete));
		var handler = new AreAllMunicipalRunsSucceededQueryHandler(reader);

		var result = await handler.Handle(new AreAllMunicipalRunsSucceededQuery(date), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Should().Be(complete);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates a run summary of the daily job of the region.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <param name="startedAtUtc">When the run started.</param>
	/// <returns>The run.</returns>
	private static RunSummary NewRun(RunStatus status, DateTime startedAtUtc)
	{
		return new RunSummary(Guid.NewGuid(), "region", RefreshJob.Daily, RunTrigger.Scheduled, 1, new DateOnly(2026, 12, 4), status, startedAtUtc, startedAtUtc.AddMinutes(1), "Mobility.Unavailable");
	}
	#endregion
}
