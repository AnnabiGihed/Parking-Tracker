using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.Events;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Tests.Features.CoverageAreas.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CoverageArea"/>: creation, jobs and required sources per kind, schedules, refresh requests,
///              publication (first, unchanged, guard rejection, admin approval, City documents) and the forward-only verification.
/// </summary>
public sealed class CoverageAreaTests
{
	#region Static Instances
	/// <summary>
	/// The moment of the first publication in most tests.
	/// </summary>
	private static readonly DateTimeOffset Night = new(2026, 12, 1, 2, 30, 0, TimeSpan.Zero);
	#endregion

	#region Creation Tests
	/// <summary>
	/// Verifies that the region code goes with the region kind only.
	/// </summary>
	[Fact]
	public void Create_CodeAndKindDisagree_ShouldFail()
	{
		CoverageArea.Create(AreaCode.Region, AreaKind.Municipality).Error.Should().Be(CoverageAreaErrors.AreaCodeDoesNotMatchKind);
		CoverageArea.Create(Code("ixelles"), AreaKind.Region).Error.Should().Be(CoverageAreaErrors.AreaCodeDoesNotMatchKind);
	}

	/// <summary>
	/// Verifies that each kind gets its jobs and the required sources of each job.
	/// </summary>
	[Fact]
	public void RequiredSourcesOf_PerKind_ShouldFollowTheKind()
	{
		var region = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;
		var ixelles = Municipality("ixelles");
		var bruxelles = Municipality(CoverageArea.CityOfBrusselsCode);

		region.Jobs.Should().Equal(RefreshJob.Daily, RefreshJob.Roadworks, RefreshJob.CitySectors, RefreshJob.VehicleModels);
		region.RequiredSourcesOf(RefreshJob.VehicleModels).Value.Should().Equal(SourceKind.VehicleModels);
		region.RequiredSourcesOf(RefreshJob.CitySectors).Value.Should().Equal(SourceKind.CitySectors);
		region.RequiredSourcesOf(RefreshJob.Daily).Value.Should().Equal(SourceKind.Rules, SourceKind.CarParks, SourceKind.Chargers, SourceKind.AreaOutlines, SourceKind.Mailles);
		region.RequiredSourcesOf(RefreshJob.Roadworks).Value.Should().Equal(SourceKind.Works);
		ixelles.Jobs.Should().Equal(RefreshJob.Daily);
		ixelles.RequiredSourcesOf(RefreshJob.Daily).Value.Should().Equal(SourceKind.Zones, SourceKind.Spaces, SourceKind.AddressPoints);
		ixelles.RequiredSourcesOf(RefreshJob.CityDocuments).Error.Code.Should().Be("CoverageArea.Job.NotServed");
		bruxelles.RequiredSourcesOf(RefreshJob.CityDocuments).Value.Should().Equal(SourceKind.CityDocuments);
	}
	#endregion

	#region Schedule Tests
	/// <summary>
	/// Verifies that a new schedule is kept and announced, and that setting it again raises nothing.
	/// </summary>
	[Fact]
	public void ChangeSchedule_NewThenSame_ShouldRaiseOnce()
	{
		var area = Municipality("ixelles");
		var schedule = RefreshSchedule.Create("45 3 * * *", enabled: true).Value;

		area.ChangeSchedule(RefreshJob.Daily, schedule, Night).IsSuccess.Should().BeTrue();
		area.ChangeSchedule(RefreshJob.Daily, RefreshSchedule.Create("45 3 * * *", enabled: true).Value, Night).IsSuccess.Should().BeTrue();

		area.Schedules[RefreshJob.Daily].Should().Be(schedule);
		var changed = area.GetDomainEvents().OfType<CoverageAreaScheduleChangedDomainEvent>().Should().ContainSingle().Subject;
		changed.AreaCode.Should().Be("ixelles");
		changed.Job.Should().Be(nameof(RefreshJob.Daily));
		changed.CronExpression.Should().Be("45 3 * * *");
		changed.OccurredOnUtc.Should().Be(Night.UtcDateTime);
	}

	/// <summary>
	/// Verifies that a job the area does not run gets no schedule and no refresh request.
	/// </summary>
	[Fact]
	public void ChangeScheduleAndRequestRefresh_JobNotServed_ShouldFail()
	{
		var area = Municipality("ixelles");
		var schedule = RefreshSchedule.Create("0 * * * *", enabled: true).Value;

		area.ChangeSchedule(RefreshJob.Roadworks, schedule, Night).IsFailure.Should().BeTrue();
		area.RequestRefresh(RefreshJob.Roadworks, Night).IsFailure.Should().BeTrue();
		area.GetDomainEvents().Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that asking for a refresh raises the request for the job.
	/// </summary>
	[Fact]
	public void RequestRefresh_ServedJob_ShouldRaiseRequest()
	{
		var area = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;

		area.RequestRefresh(RefreshJob.Roadworks, Night).IsSuccess.Should().BeTrue();

		var requested = area.GetDomainEvents().OfType<RefreshRequestedDomainEvent>().Should().ContainSingle().Subject;
		requested.CoverageAreaId.Should().Be(area.Id.Value);
		requested.Job.Should().Be(nameof(RefreshJob.Roadworks));
	}
	#endregion

	#region Publication Tests
	/// <summary>
	/// Verifies that the first dataset of a source is published and announced without a superseded snapshot.
	/// </summary>
	[Fact]
	public void PublishDataset_First_ShouldPublish()
	{
		var area = Municipality("ixelles");
		var snapshot = DatasetSnapshotId.New();

		var result = area.PublishDataset(SourceKind.Zones, snapshot, 1200, Hash('a'), PublicationGuard.Default, Night);

		result.Value.Should().Be(PublicationOutcome.Published);
		var dataset = area.Datasets.Should().ContainSingle().Subject;
		dataset.SnapshotId.Should().Be(snapshot);
		dataset.RowCount.Should().Be(1200);
		dataset.VerifiedAtUtc.Should().Be(Night.UtcDateTime);
		var published = area.GetDomainEvents().OfType<DatasetPublishedDomainEvent>().Should().ContainSingle().Subject;
		published.SnapshotId.Should().Be(snapshot.Value);
		published.SupersededSnapshotId.Should().BeNull();
		published.Source.Should().Be(nameof(SourceKind.Zones));
	}

	/// <summary>
	/// Verifies that the same content keeps the published snapshot and only moves the verification moment forward.
	/// </summary>
	[Fact]
	public void PublishDataset_SameHash_ShouldOnlyVerify()
	{
		var area = Municipality("ixelles");
		var first = DatasetSnapshotId.New();
		area.PublishDataset(SourceKind.Zones, first, 1200, Hash('a'), PublicationGuard.Default, Night);
		var nextNight = Night.AddDays(1);

		var result = area.PublishDataset(SourceKind.Zones, DatasetSnapshotId.New(), 1200, Hash('a'), PublicationGuard.Default, nextNight);

		result.Value.Should().Be(PublicationOutcome.VerifiedUnchanged);
		var dataset = area.Datasets.Single();
		dataset.SnapshotId.Should().Be(first);
		dataset.VerifiedAtUtc.Should().Be(nextNight.UtcDateTime);
		area.GetDomainEvents().OfType<DatasetVerifiedUnchangedDomainEvent>().Should().ContainSingle()
			.Which.VerifiedAtUtc.Should().Be(nextNight.UtcDateTime);
	}

	/// <summary>
	/// Verifies that new content within the guard replaces the dataset and names the superseded snapshot.
	/// </summary>
	[Fact]
	public void PublishDataset_NewContentWithinGuard_ShouldReplace()
	{
		var area = Municipality("ixelles");
		var first = DatasetSnapshotId.New();
		var second = DatasetSnapshotId.New();
		area.PublishDataset(SourceKind.Zones, first, 1000, Hash('a'), PublicationGuard.Default, Night);

		var result = area.PublishDataset(SourceKind.Zones, second, 800, Hash('b'), PublicationGuard.Default, Night.AddDays(1));

		result.Value.Should().Be(PublicationOutcome.Published);
		area.Datasets.Single().SnapshotId.Should().Be(second);
		area.GetDomainEvents().OfType<DatasetPublishedDomainEvent>().Last().SupersededSnapshotId.Should().Be(first.Value);
	}

	/// <summary>
	/// Verifies that a drop beyond the guard keeps the published dataset, raises the rejection and records the failure.
	/// </summary>
	[Fact]
	public void PublishDataset_DropBeyondGuard_ShouldRejectAndRecordFailure()
	{
		var area = Municipality("ixelles");
		var first = DatasetSnapshotId.New();
		var refused = DatasetSnapshotId.New();
		area.PublishDataset(SourceKind.Zones, first, 1000, Hash('a'), PublicationGuard.Default, Night);
		var nextNight = Night.AddDays(1);

		var result = area.PublishDataset(SourceKind.Zones, refused, 10, Hash('b'), PublicationGuard.Default, nextNight);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(FailureCode.GuardRejectedValue);
		var dataset = area.Datasets.Single();
		dataset.SnapshotId.Should().Be(first);
		dataset.VerifiedAtUtc.Should().Be(Night.UtcDateTime);
		dataset.LastFailureCode.Should().Be(FailureCode.GuardRejected);
		dataset.LastFailedAtUtc.Should().Be(nextNight.UtcDateTime);
		var rejected = area.GetDomainEvents().OfType<DatasetRejectedDomainEvent>().Should().ContainSingle().Subject;
		rejected.SnapshotId.Should().Be(refused.Value);
		rejected.FailureCode.Should().Be(FailureCode.GuardRejectedValue);
	}

	/// <summary>
	/// Verifies that an empty first dataset is refused and leaves the source unpublished.
	/// </summary>
	[Fact]
	public void PublishDataset_EmptyFirst_ShouldReject()
	{
		var area = Municipality("ixelles");

		var result = area.PublishDataset(SourceKind.Zones, DatasetSnapshotId.New(), 0, Hash('a'), PublicationGuard.Default, Night);

		result.Error.Should().Be(CoverageAreaErrors.GuardNoRows);
		area.Datasets.Should().BeEmpty();
		area.GetDomainEvents().OfType<DatasetRejectedDomainEvent>().Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that an admin-approved snapshot is published without asking the guard again.
	/// </summary>
	[Fact]
	public void PublishApprovedDataset_RefusedByGuard_ShouldPublish()
	{
		var area = Municipality("ixelles");
		area.PublishDataset(SourceKind.Zones, DatasetSnapshotId.New(), 1000, Hash('a'), PublicationGuard.Default, Night);
		var approved = DatasetSnapshotId.New();

		var result = area.PublishApprovedDataset(SourceKind.Zones, approved, 10, Hash('b'), Night.AddHours(8));

		result.IsSuccess.Should().BeTrue();
		area.Datasets.Single().SnapshotId.Should().Be(approved);
		area.Datasets.Single().RowCount.Should().Be(10);
	}

	/// <summary>
	/// Verifies that a source the kind does not serve is refused.
	/// </summary>
	[Fact]
	public void PublishDataset_SourceNotServed_ShouldFail()
	{
		var area = Municipality("ixelles");

		var result = area.PublishDataset(SourceKind.Rules, DatasetSnapshotId.New(), 10, Hash('a'), PublicationGuard.Default, Night);

		result.Error.Should().Be(CoverageAreaErrors.SourceNotServed(SourceKind.Rules, AreaKind.Municipality));
	}

	/// <summary>
	/// Verifies that the region serves the three reference data sources without a job, for the seed of ADR-0043.
	/// </summary>
	/// <param name="source">The reference source.</param>
	[Theory]
	[InlineData(SourceKind.Municipalities)]
	[InlineData(SourceKind.CitySectors)]
	[InlineData(SourceKind.ToleranceSectors)]
	public void PublishDataset_ReferenceSourceOnTheRegion_ShouldPublish(SourceKind source)
	{
		var area = CoverageArea.Create(AreaCode.Region, AreaKind.Region).Value;

		var result = area.PublishDataset(source, DatasetSnapshotId.New(), 10, Hash('a'), PublicationGuard.Default, Night);

		result.Value.Should().Be(PublicationOutcome.Published);
	}

	/// <summary>
	/// Verifies that a municipality refuses the reference data sources: they belong to the region only.
	/// </summary>
	/// <param name="source">The reference source.</param>
	[Theory]
	[InlineData(SourceKind.Municipalities)]
	[InlineData(SourceKind.CitySectors)]
	[InlineData(SourceKind.ToleranceSectors)]
	public void PublishDataset_ReferenceSourceOnAMunicipality_ShouldFail(SourceKind source)
	{
		var area = Municipality("ixelles");

		var result = area.PublishDataset(source, DatasetSnapshotId.New(), 10, Hash('a'), PublicationGuard.Default, Night);

		result.Error.Should().Be(CoverageAreaErrors.SourceNotServed(source, AreaKind.Municipality));
	}

	/// <summary>
	/// Verifies that a verification earlier than the recorded one is refused as a conflict, published or unchanged.
	/// </summary>
	/// <param name="sameContent">Whether the late snapshot has the published content.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void PublishDataset_VerificationMovesBack_ShouldConflict(bool sameContent)
	{
		var area = Municipality("ixelles");
		area.PublishDataset(SourceKind.Zones, DatasetSnapshotId.New(), 1000, Hash('a'), PublicationGuard.Default, Night);

		var result = area.PublishDataset(SourceKind.Zones, DatasetSnapshotId.New(), 1000, Hash(sameContent ? 'a' : 'b'), PublicationGuard.Default, Night.AddMinutes(-1));

		result.Error.Should().Be(CoverageAreaErrors.VerificationMovedBack);
		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
		area.Datasets.Single().VerifiedAtUtc.Should().Be(Night.UtcDateTime);
	}

	/// <summary>
	/// Verifies that new City document fingerprints announce a changed official list, and the first ones do not.
	/// </summary>
	[Fact]
	public void PublishDataset_CityDocumentsChanged_ShouldRaiseOfficialListChanged()
	{
		var area = Municipality(CoverageArea.CityOfBrusselsCode);
		area.PublishDataset(SourceKind.CityDocuments, DatasetSnapshotId.New(), 12, Hash('a'), PublicationGuard.Default, Night);
		area.GetDomainEvents().OfType<OfficialListChangedDomainEvent>().Should().BeEmpty();
		var changed = DatasetSnapshotId.New();

		area.PublishDataset(SourceKind.CityDocuments, changed, 12, Hash('b'), PublicationGuard.Default, Night.AddHours(6));

		area.GetDomainEvents().OfType<OfficialListChangedDomainEvent>().Should().ContainSingle()
			.Which.SnapshotId.Should().Be(changed.Value);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates an area code that is known to be valid.
	/// </summary>
	/// <param name="text">The slug.</param>
	/// <returns>The code.</returns>
	private static AreaCode Code(string text) => AreaCode.Create(text).Value;

	/// <summary>
	/// Creates a municipality area.
	/// </summary>
	/// <param name="code">The slug of the municipality.</param>
	/// <returns>The area.</returns>
	private static CoverageArea Municipality(string code) => CoverageArea.Create(Code(code), AreaKind.Municipality).Value;

	/// <summary>
	/// Creates a content hash of one repeated hexadecimal digit.
	/// </summary>
	/// <param name="digit">The digit.</param>
	/// <returns>The hash.</returns>
	private static ContentHash Hash(char digit) => ContentHash.Create(new string(digit, 64)).Value;
	#endregion
}
