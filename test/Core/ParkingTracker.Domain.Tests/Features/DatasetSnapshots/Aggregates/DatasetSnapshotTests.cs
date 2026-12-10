using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.DatasetSnapshots.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Tests.Features.DatasetSnapshots.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the life of a <see cref="DatasetSnapshot"/>: staged, validated, published or rejected, superseded, and
///              the admin approval of a rejected snapshot; every other move is refused as a conflict.
/// </summary>
public sealed class DatasetSnapshotTests
{
	#region Static Instances
	/// <summary>
	/// The moment the rows are fetched.
	/// </summary>
	private static readonly DateTimeOffset Fetched = new(2026, 12, 1, 2, 31, 0, TimeSpan.FromHours(1));
	#endregion

	#region Lifecycle Tests
	/// <summary>
	/// Verifies that a staged snapshot keeps its facts in UTC and raises no event.
	/// </summary>
	[Fact]
	public void Stage_Rows_ShouldBeStaged()
	{
		var snapshot = Staged();

		snapshot.Status.Should().Be(SnapshotStatus.Staged);
		snapshot.Source.Should().Be(SourceKind.Zones);
		snapshot.RowCount.Should().Be(1200);
		snapshot.FetchedAtUtc.Should().Be(Fetched.UtcDateTime);
		snapshot.FetchedAtUtc.Kind.Should().Be(DateTimeKind.Utc);
		snapshot.GetDomainEvents().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that staging with a known identifier keeps it, so rows copied under it belong to the snapshot, and that staging without one gets a new identifier.
	/// </summary>
	[Fact]
	public void Stage_WithAKnownIdentifier_ShouldKeepIt()
	{
		var id = DatasetSnapshotId.New();

		var known = DatasetSnapshot.Stage(id, AreaCode.Region, SourceKind.Rules, Hash(), 5, Fetched).Value;
		var generated = DatasetSnapshot.Stage(AreaCode.Region, SourceKind.Rules, Hash(), 5, Fetched).Value;

		known.Id.Should().Be(id);
		known.Status.Should().Be(SnapshotStatus.Staged);
		generated.Id.Should().NotBe(id);
	}

	/// <summary>
	/// Verifies that staging with a known identifier still refuses a negative row count.
	/// </summary>
	[Fact]
	public void Stage_WithAKnownIdentifierAndNegativeRows_ShouldFail()
	{
		DatasetSnapshot.Stage(DatasetSnapshotId.New(), AreaCode.Region, SourceKind.Rules, Hash(), -1, Fetched).Error.Should().Be(CoverageAreaErrors.RowCountInvalid);
	}

	/// <summary>
	/// Verifies that a negative row count is refused.
	/// </summary>
	[Fact]
	public void Stage_NegativeRows_ShouldFail()
	{
		DatasetSnapshot.Stage(AreaCode.Region, SourceKind.Rules, Hash(), -1, Fetched).Error.Should().Be(CoverageAreaErrors.RowCountInvalid);
	}

	/// <summary>
	/// Verifies the main path: staged, validated, published, superseded.
	/// </summary>
	[Fact]
	public void Lifecycle_PublishedThenSuperseded_ShouldMoveInOrder()
	{
		var snapshot = Staged();

		snapshot.MarkValidated().IsSuccess.Should().BeTrue();
		snapshot.MarkPublished().IsSuccess.Should().BeTrue();
		snapshot.Status.Should().Be(SnapshotStatus.Published);
		snapshot.MarkSuperseded().IsSuccess.Should().BeTrue();

		snapshot.Status.Should().Be(SnapshotStatus.Superseded);
		snapshot.RejectionCode.Should().BeNull();
	}

	/// <summary>
	/// Verifies that invalid rows reject a staged snapshot and the guard a validated one, keeping the code.
	/// </summary>
	/// <param name="validateFirst">Whether the snapshot was validated before the rejection.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Reject_StagedOrValidated_ShouldKeepCode(bool validateFirst)
	{
		var snapshot = Staged();
		if (validateFirst)
		{
			snapshot.MarkValidated();
		}

		snapshot.Reject(FailureCode.GuardRejected).IsSuccess.Should().BeTrue();

		snapshot.Status.Should().Be(SnapshotStatus.Rejected);
		snapshot.RejectionCode.Should().Be(FailureCode.GuardRejected);
	}

	/// <summary>
	/// Verifies that an admin approval publishes a rejected snapshot, which can later be superseded.
	/// </summary>
	[Fact]
	public void ApprovePublication_Rejected_ShouldPublish()
	{
		var snapshot = Staged();
		snapshot.MarkValidated();
		snapshot.Reject(FailureCode.GuardRejected);

		snapshot.ApprovePublication().IsSuccess.Should().BeTrue();

		snapshot.Status.Should().Be(SnapshotStatus.Published);
		snapshot.MarkSuperseded().IsSuccess.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an admin may discard a rejected snapshot, which keeps its status because the caller deletes it.
	/// </summary>
	[Fact]
	public void Discard_Rejected_ShouldSucceed()
	{
		var snapshot = Staged();
		snapshot.MarkValidated();
		snapshot.Reject(FailureCode.GuardRejected);

		snapshot.Discard().IsSuccess.Should().BeTrue();

		snapshot.Status.Should().Be(SnapshotStatus.Rejected);
	}

	/// <summary>
	/// Verifies that a snapshot that is not rejected cannot be discarded: not a staged, a validated, a published or a superseded one.
	/// </summary>
	[Fact]
	public void Discard_NotRejected_ShouldConflict()
	{
		var snapshot = Staged();

		AssertDiscardRefused(snapshot, SnapshotStatus.Staged);
		snapshot.MarkValidated();
		AssertDiscardRefused(snapshot, SnapshotStatus.Validated);
		snapshot.MarkPublished();
		AssertDiscardRefused(snapshot, SnapshotStatus.Published);
		snapshot.MarkSuperseded();
		AssertDiscardRefused(snapshot, SnapshotStatus.Superseded);
	}
	#endregion

	#region Refused Move Tests
	/// <summary>
	/// Verifies that moves the life of a snapshot does not allow are refused as conflicts and change nothing.
	/// </summary>
	[Fact]
	public void Moves_OutOfOrder_ShouldConflict()
	{
		var snapshot = Staged();

		AssertRefused(snapshot.MarkPublished(), SnapshotStatus.Staged, SnapshotStatus.Published);
		AssertRefused(snapshot.ApprovePublication(), SnapshotStatus.Staged, SnapshotStatus.Published);
		AssertRefused(snapshot.MarkSuperseded(), SnapshotStatus.Staged, SnapshotStatus.Superseded);
		snapshot.MarkValidated();
		AssertRefused(snapshot.MarkValidated(), SnapshotStatus.Validated, SnapshotStatus.Validated);
		snapshot.MarkPublished();
		AssertRefused(snapshot.Reject(FailureCode.GuardRejected), SnapshotStatus.Published, SnapshotStatus.Rejected);
		snapshot.MarkSuperseded();
		AssertRefused(snapshot.MarkPublished(), SnapshotStatus.Superseded, SnapshotStatus.Published);

		snapshot.Status.Should().Be(SnapshotStatus.Superseded);
		snapshot.RejectionCode.Should().BeNull();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Stages a snapshot of 1,200 zone rows for Ixelles.
	/// </summary>
	/// <returns>The staged snapshot.</returns>
	private static DatasetSnapshot Staged()
	{
		return DatasetSnapshot.Stage(AreaCode.Create("ixelles").Value, SourceKind.Zones, Hash(), 1200, Fetched).Value;
	}

	/// <summary>
	/// Creates a content hash.
	/// </summary>
	/// <returns>The hash.</returns>
	private static ContentHash Hash() => ContentHash.Create(new string('c', 64)).Value;

	/// <summary>
	/// Asserts that discarding a snapshot is refused as a conflict that names its status, and changes nothing.
	/// </summary>
	/// <param name="snapshot">The snapshot.</param>
	/// <param name="status">The status the snapshot has.</param>
	private static void AssertDiscardRefused(DatasetSnapshot snapshot, SnapshotStatus status)
	{
		var result = snapshot.Discard();

		result.Error.Should().Be(DatasetSnapshotErrors.DiscardNotAllowed(status));
		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
		snapshot.Status.Should().Be(status);
	}

	/// <summary>
	/// Asserts that a move was refused as a conflict between two statuses.
	/// </summary>
	/// <param name="result">The result of the move.</param>
	/// <param name="from">The status the snapshot had.</param>
	/// <param name="to">The status asked for.</param>
	private static void AssertRefused(Result result, SnapshotStatus from, SnapshotStatus to)
	{
		result.Error.Should().Be(DatasetSnapshotErrors.TransitionNotAllowed(from, to));
		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
	}
	#endregion
}
