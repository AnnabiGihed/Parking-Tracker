using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;

namespace ParkingTracker.Backend.Application.Tests.Features.PublishedData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Builds the areas and published datasets the data query tests read: an area that published one source at a moment, and
///              the matching entry of a read.
/// </summary>
internal static class PublishedDataTestData
{
	#region Static Instances
	/// <summary>
	/// The moment the tests run at.
	/// </summary>
	public static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
	#endregion

	#region Public Methods
	/// <summary>
	/// Makes an area that published a source at a moment.
	/// </summary>
	/// <param name="code">The area code; <c>region</c> makes the region.</param>
	/// <param name="source">The source it published.</param>
	/// <param name="snapshot">The snapshot it published.</param>
	/// <param name="verifiedAt">When the dataset was verified.</param>
	/// <returns>The area.</returns>
	public static CoverageArea AreaPublishing(string code, SourceKind source, DatasetSnapshotId snapshot, DateTimeOffset verifiedAt)
	{
		var area = EmptyArea(code);
		area.PublishDataset(source, snapshot, 100, ContentHash.Compute([1]), PublicationGuard.Default, verifiedAt).IsSuccess.Should().BeTrue();
		return area;
	}

	/// <summary>
	/// Makes an area without datasets.
	/// </summary>
	/// <param name="code">The area code; <c>region</c> makes the region.</param>
	/// <returns>The area.</returns>
	public static CoverageArea EmptyArea(string code)
	{
		var areaCode = AreaCode.Create(code).Value;
		return CoverageArea.Create(areaCode, areaCode.IsRegion ? AreaKind.Region : AreaKind.Municipality).Value;
	}

	/// <summary>
	/// Makes the entry of a read that matches a published dataset.
	/// </summary>
	/// <param name="area">The area.</param>
	/// <param name="snapshot">The snapshot.</param>
	/// <param name="verifiedAt">When it was verified.</param>
	/// <returns>The entry.</returns>
	public static PublishedSource ReadOf(string area, DatasetSnapshotId snapshot, DateTimeOffset verifiedAt)
	{
		return new PublishedSource(AreaCode.Create(area).Value, snapshot, verifiedAt.UtcDateTime);
	}
	#endregion
}
