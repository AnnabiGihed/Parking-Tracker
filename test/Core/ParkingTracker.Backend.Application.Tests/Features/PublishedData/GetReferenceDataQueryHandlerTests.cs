using NSubstitute;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReferenceData;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;

namespace ParkingTracker.Backend.Application.Tests.Features.PublishedData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="GetReferenceDataQueryHandler"/> with the reader replaced (ADR-0043): the three sets come back as
///              one row with one freshness entry each, the entity tag is the same for the same snapshots and another when one set is
///              published again, and a set that was never published is the stale error, never an empty answer.
/// </summary>
public sealed class GetReferenceDataQueryHandlerTests
{
	#region Fields
	/// <summary>
	/// The reader of published rows.
	/// </summary>
	private readonly IPublishedDataReader reader = Substitute.For<IPublishedDataReader>();
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that the three sets are one row, with a fresh freshness entry per source.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithThePublishedSets_ShouldAnswerOneRowWithAFreshEntryPerSource()
	{
		GivenPublished(DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());

		var result = await new GetReferenceDataQueryHandler(reader).Handle(new GetReferenceDataQuery(), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Should().ContainSingle();
		result.Value.Rows[0].Municipalities.Should().ContainSingle();
		result.Value.Freshness.Select(entry => entry.Source).Should().Equal(SourceKind.Municipalities, SourceKind.CitySectors, SourceKind.ToleranceSectors);
		result.Value.Freshness.Should().OnlyContain(entry => entry.Status == FreshnessStatus.Fresh);
		result.Value.EntityTag.Should().MatchRegex("^\"[0-9a-f]{32}\"$");
	}

	/// <summary>
	/// Verifies that the same snapshots give the same entity tag and that one set published again gives another.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenOneSetIsPublishedAgain_ShouldChangeTheEntityTagOnlyThen()
	{
		var (first, second, third, newer) = (DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());
		var handler = new GetReferenceDataQueryHandler(reader);
		GivenPublished(first, second, third);
		var before = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;
		var again = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;
		GivenPublished(first, newer, third);

		var after = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;

		again.Should().Be(before);
		after.Should().NotBe(before);
	}

	/// <summary>
	/// Verifies that a set never published is the stale error naming the source.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithASetNeverPublished_ShouldBeTheStaleError()
	{
		GivenPublished(DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());
		_ = reader.ReadCitySectorsAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<SectorDefinition>([], []));

		var result = await new GetReferenceDataQueryHandler(reader).Handle(new GetReferenceDataQuery(), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be("parking-data-stale");
		result.Error.Message.Should().Contain("CitySectors");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the reader answer one published set per source, each from the given snapshot.
	/// </summary>
	/// <param name="municipalities">The snapshot of the municipalities.</param>
	/// <param name="citySectors">The snapshot of the City sectors.</param>
	/// <param name="toleranceSectors">The snapshot of the tolerance sectors.</param>
	private void GivenPublished(DatasetSnapshotId municipalities, DatasetSnapshotId citySectors, DatasetSnapshotId toleranceSectors)
	{
		var moment = PublishedDataTestData.Now.AddHours(-1);
		var municipality = new Municipality("ixelles", "Ixelles", "Elsene", "IXELLES", MunicipalityKind.Mailles, [], [], null);
		var sector = new SectorDefinition("louise", "Louise", "Louiza", null, null, [], [], []);
		_ = reader.ReadMunicipalitiesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<Municipality>([municipality], [PublishedDataTestData.ReadOf("region", municipalities, moment)]));
		_ = reader.ReadCitySectorsAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<SectorDefinition>([sector], [PublishedDataTestData.ReadOf("region", citySectors, moment)]));
		_ = reader.ReadToleranceSectorsAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<SectorDefinition>([sector], [PublishedDataTestData.ReadOf("region", toleranceSectors, moment)]));
	}
	#endregion
}
