using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Administration.Commands.ApproveDataset;
using ParkingTracker.Backend.Application.Features.Administration.Commands.ChangeAreaSchedule;
using ParkingTracker.Backend.Application.Features.Administration.Commands.DiscardDataset;
using ParkingTracker.Backend.Application.Features.Administration.Commands.RequestRefresh;
using ParkingTracker.Backend.Application.Features.Administration.Errors;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.Administration;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the four admin command handlers with the ports replaced: a schedule change and a refresh request
///              look the area up, call the domain and save once, and save nothing when the area, the cron expression or the job is
///              refused; an approval publishes a rejected snapshot through its area and supersedes the one it replaces; a discard
///              deletes a rejected snapshot only.
/// </summary>
public sealed class AdminCommandHandlerTests
{
	#region Fields
	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas = Substitute.For<ICoverageAreaRepository>();

	/// <summary>
	/// The dataset snapshots.
	/// </summary>
	private readonly IDatasetSnapshotRepository snapshots = Substitute.For<IDatasetSnapshotRepository>();

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero));
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminCommandHandlerTests"/> class.
	/// </summary>
	public AdminCommandHandlerTests()
	{
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
	}
	#endregion

	#region Change Schedule Tests
	/// <summary>
	/// Verifies that a new schedule is applied to the area and saved once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChangeSchedule_KnownArea_ShouldChangeTheScheduleAndSaveOnce()
	{
		var area = NewRegion();
		_ = areas.FindByCodeAsync(AreaCode.Region, Arg.Any<CancellationToken>()).Returns(area);
		var handler = new ChangeAreaScheduleCommandHandler(areas, unitOfWork, clock);

		var result = await handler.Handle(new ChangeAreaScheduleCommand("region", RefreshJob.Daily, "0 6 * * *", false), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		area.Schedules[RefreshJob.Daily].CronExpression.Should().Be("0 6 * * *");
		area.Schedules[RefreshJob.Daily].Enabled.Should().BeFalse();
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies the refusals of a schedule change, each without a save: an invalid area code, an invalid cron expression, an
	/// unknown area and a job the area does not run.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ChangeSchedule_InvalidInput_ShouldFailWithoutSaving()
	{
		_ = areas.FindByCodeAsync(AreaCode.Region, Arg.Any<CancellationToken>()).Returns(NewRegion());
		var handler = new ChangeAreaScheduleCommandHandler(areas, unitOfWork, clock);

		var badCode = await handler.Handle(new ChangeAreaScheduleCommand("not an area!", RefreshJob.Daily, "0 6 * * *", true), CancellationToken.None);
		var badCron = await handler.Handle(new ChangeAreaScheduleCommand("region", RefreshJob.Daily, "nonsense", true), CancellationToken.None);
		var unknown = await handler.Handle(new ChangeAreaScheduleCommand("bruxelles", RefreshJob.Daily, "0 6 * * *", true), CancellationToken.None);
		var wrongJob = await handler.Handle(new ChangeAreaScheduleCommand("region", RefreshJob.CityDocuments, "0 6 * * *", true), CancellationToken.None);

		badCode.IsFailure.Should().BeTrue();
		badCron.IsFailure.Should().BeTrue();
		unknown.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
		wrongJob.IsFailure.Should().BeTrue();
		await unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
	}
	#endregion

	#region Request Refresh Tests
	/// <summary>
	/// Verifies that a request for a job the area runs raises the event through the area and saves once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RequestRefresh_KnownAreaAndJob_ShouldRaiseTheEventAndSaveOnce()
	{
		var area = NewRegion();
		_ = areas.FindByCodeAsync(AreaCode.Region, Arg.Any<CancellationToken>()).Returns(area);
		var handler = new RequestRefreshCommandHandler(areas, unitOfWork, clock);

		var result = await handler.Handle(new RequestRefreshCommand(Guid.NewGuid(), Guid.NewGuid(), "region", RefreshJob.Roadworks), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		area.GetDomainEvents().OfType<RefreshRequestedDomainEvent>().Should().ContainSingle().Which.Job.Should().Be(nameof(RefreshJob.Roadworks));
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an unknown area and a job the area does not run are refused without a save.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RequestRefresh_UnknownAreaOrJob_ShouldFailWithoutSaving()
	{
		_ = areas.FindByCodeAsync(AreaCode.Region, Arg.Any<CancellationToken>()).Returns(NewRegion());
		var handler = new RequestRefreshCommandHandler(areas, unitOfWork, clock);

		var unknown = await handler.Handle(new RequestRefreshCommand(Guid.NewGuid(), Guid.NewGuid(), "bruxelles", RefreshJob.Daily), CancellationToken.None);
		var wrongJob = await handler.Handle(new RequestRefreshCommand(Guid.NewGuid(), Guid.NewGuid(), "region", RefreshJob.CityDocuments), CancellationToken.None);

		unknown.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
		wrongJob.IsFailure.Should().BeTrue();
		await unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
	}
	#endregion

	#region Approve Tests
	/// <summary>
	/// Verifies that approving a rejected snapshot makes it published, records it on the area and saves once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Approve_RejectedSnapshot_ShouldPublishItThroughTheAreaAndSave()
	{
		var area = NewRegion();
		var snapshot = NewRejectedSnapshot();
		_ = snapshots.FindByIdAsync(snapshot.Id, Arg.Any<CancellationToken>()).Returns(snapshot);
		_ = areas.FindByCodeAsync(AreaCode.Region, Arg.Any<CancellationToken>()).Returns(area);
		var handler = new ApproveDatasetCommandHandler(snapshots, areas, unitOfWork, clock);

		var result = await handler.Handle(new ApproveDatasetCommand(snapshot.Id.Value), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		snapshot.Status.Should().Be(SnapshotStatus.Published);
		area.Datasets.Should().ContainSingle(dataset => dataset.Source == SourceKind.Rules && dataset.SnapshotId == snapshot.Id);
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a rejected snapshot fetched before the dataset that is published now is refused as a conflict, without a save.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Approve_SnapshotOlderThanThePublishedOne_ShouldFailAsConflictWithoutSaving()
	{
		var area = NewRegion();
		var published = DatasetSnapshot.Stage(AreaCode.Region, SourceKind.Rules, ContentHash.Compute(Guid.NewGuid().ToByteArray()), 5, clock.GetUtcNow().AddHours(1)).Value;
		_ = area.PublishApprovedDataset(SourceKind.Rules, published.Id, 5, published.ContentHash, clock.GetUtcNow());
		var older = NewRejectedSnapshot();
		_ = snapshots.FindByIdAsync(older.Id, Arg.Any<CancellationToken>()).Returns(older);
		_ = snapshots.FindByIdAsync(published.Id, Arg.Any<CancellationToken>()).Returns(published);
		_ = areas.FindByCodeAsync(AreaCode.Region, Arg.Any<CancellationToken>()).Returns(area);
		var handler = new ApproveDatasetCommandHandler(snapshots, areas, unitOfWork, clock);

		var result = await handler.Handle(new ApproveDatasetCommand(older.Id.Value), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
		result.Error.Should().Be(AdministrationErrors.SnapshotOlderThanPublished);
		older.Status.Should().Be(SnapshotStatus.Rejected);
		await unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
	}

	/// <summary>
	/// Verifies that the idempotency key holds the account: the same request identifier of two admins gives two keys, and a repeat of one admin the same key.
	/// </summary>
	[Fact]
	public void RequestRefresh_IdempotencyKey_ShouldCombineTheAccountAndTheRequestId()
	{
		var request = Guid.NewGuid();
		var first = new RequestRefreshCommand(Guid.NewGuid(), request, "region", RefreshJob.Daily);
		var repeat = first with { };
		var otherAdmin = first with { AccountId = Guid.NewGuid() };

		repeat.IdempotencyKey.Should().Be(first.IdempotencyKey);
		otherAdmin.IdempotencyKey.Should().NotBe(first.IdempotencyKey);
		first.IdempotencyKey.Should().NotBe(request);
	}

	/// <summary>
	/// Verifies that an unknown snapshot, a snapshot of an unknown area and a snapshot that is not rejected are refused without a save.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Approve_UnknownSnapshotOrAreaOrNotRejected_ShouldFailWithoutSaving()
	{
		var stored = DatasetSnapshot.Stage(AreaCode.Region, SourceKind.Rules, ContentHash.Compute([1]), 3, clock.GetUtcNow()).Value;
		var orphan = NewRejectedSnapshot();
		_ = snapshots.FindByIdAsync(stored.Id, Arg.Any<CancellationToken>()).Returns(stored);
		_ = snapshots.FindByIdAsync(orphan.Id, Arg.Any<CancellationToken>()).Returns(orphan);
		_ = areas.FindByCodeAsync(AreaCode.Region, Arg.Any<CancellationToken>()).Returns(callInfo => stored.Status == SnapshotStatus.Staged && orphan.Status == SnapshotStatus.Rejected ? null : NewRegion());
		var handler = new ApproveDatasetCommandHandler(snapshots, areas, unitOfWork, clock);

		var unknown = await handler.Handle(new ApproveDatasetCommand(Guid.NewGuid()), CancellationToken.None);
		var noArea = await handler.Handle(new ApproveDatasetCommand(orphan.Id.Value), CancellationToken.None);

		unknown.Error.Should().Be(AdministrationErrors.SnapshotNotFound);
		noArea.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
		_ = areas.FindByCodeAsync(AreaCode.Region, Arg.Any<CancellationToken>()).Returns(NewRegion());
		var notRejected = await handler.Handle(new ApproveDatasetCommand(stored.Id.Value), CancellationToken.None);
		notRejected.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
		await unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
	}
	#endregion

	#region Discard Tests
	/// <summary>
	/// Verifies that a rejected snapshot is deleted and the change saved once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Discard_RejectedSnapshot_ShouldDeleteItAndSave()
	{
		var snapshot = NewRejectedSnapshot();
		_ = snapshots.FindByIdAsync(snapshot.Id, Arg.Any<CancellationToken>()).Returns(snapshot);
		var handler = new DiscardDatasetCommandHandler(snapshots, unitOfWork);

		var result = await handler.Handle(new DiscardDatasetCommand(snapshot.Id.Value), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		await snapshots.Received(1).DeleteAsync(snapshot, Arg.Any<CancellationToken>());
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an unknown snapshot is not found and a snapshot that is not rejected is a conflict, neither deleted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Discard_UnknownOrNotRejectedSnapshot_ShouldFailWithoutDeleting()
	{
		var staged = DatasetSnapshot.Stage(AreaCode.Region, SourceKind.Rules, ContentHash.Compute([2]), 3, clock.GetUtcNow()).Value;
		_ = snapshots.FindByIdAsync(staged.Id, Arg.Any<CancellationToken>()).Returns(staged);
		var handler = new DiscardDatasetCommandHandler(snapshots, unitOfWork);

		var unknown = await handler.Handle(new DiscardDatasetCommand(Guid.NewGuid()), CancellationToken.None);
		var notRejected = await handler.Handle(new DiscardDatasetCommand(staged.Id.Value), CancellationToken.None);

		unknown.Error.Should().Be(AdministrationErrors.SnapshotNotFound);
		notRejected.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
		await snapshots.DidNotReceiveWithAnyArgs().DeleteAsync(default!, default);
		await unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the region area.
	/// </summary>
	/// <returns>The area.</returns>
	private static CoverageArea NewRegion()
	{
		return CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;
	}

	/// <summary>
	/// Creates a rejected rules snapshot of the region.
	/// </summary>
	/// <returns>The snapshot.</returns>
	private DatasetSnapshot NewRejectedSnapshot()
	{
		var snapshot = DatasetSnapshot.Stage(AreaCode.Region, SourceKind.Rules, ContentHash.Compute(Guid.NewGuid().ToByteArray()), 5, clock.GetUtcNow()).Value;
		_ = snapshot.Reject(FailureCode.GuardRejected);
		return snapshot;
	}
	#endregion
}
