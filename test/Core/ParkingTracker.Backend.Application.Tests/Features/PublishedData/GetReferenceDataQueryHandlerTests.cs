using NSubstitute;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetReferenceData;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;

namespace ParkingTracker.Backend.Application.Tests.Features.PublishedData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="GetReferenceDataQueryHandler"/> with the reader replaced (ADR-0043): the three sets come back as
///              one row with one freshness entry each, the entity tag is the same for the same snapshots and another when one set is
///              published again, and a municipality or sector set that was never published is the stale error, never an empty answer, while unpublished vehicle makes
///              are an empty list with a stable entity tag.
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
	/// Verifies that the four sets are one row, with a fresh freshness entry per source.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithThePublishedSets_ShouldAnswerOneRowWithAFreshEntryPerSource()
	{
		GivenPublished(DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());

		var result = await new GetReferenceDataQueryHandler(reader).Handle(new GetReferenceDataQuery(), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows.Should().ContainSingle();
		result.Value.Rows[0].Municipalities.Should().ContainSingle();
		result.Value.Rows[0].VehicleMakes.Should().ContainSingle().Which.Code.Should().Be("renault");
		result.Value.Freshness.Select(entry => entry.Source).Should().Equal(SourceKind.Municipalities, SourceKind.CitySectors, SourceKind.ToleranceSectors, SourceKind.VehicleMakes);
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
		var (first, second, third, fourth, newer) = (DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());
		var handler = new GetReferenceDataQueryHandler(reader);
		GivenPublished(first, second, third, fourth);
		var before = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;
		var again = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;
		GivenPublished(first, newer, third, fourth);
		var afterSectors = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;
		GivenPublished(first, second, third, newer);

		var afterMakes = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;

		again.Should().Be(before);
		afterSectors.Should().NotBe(before);
		afterMakes.Should().NotBe(before, "the vehicle makes are part of the entity tag");
	}

	/// <summary>
	/// Verifies that vehicle makes never published are an empty list with no freshness entry, not an error.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithoutPublishedVehicleMakes_ShouldAnswerEmptyMakesAndTheOtherLists()
	{
		GivenPublished(DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());
		GivenMakesNeverPublished();

		var result = await new GetReferenceDataQueryHandler(reader).Handle(new GetReferenceDataQuery(), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Rows[0].Municipalities.Should().ContainSingle();
		result.Value.Rows[0].VehicleMakes.Should().BeEmpty();
		result.Value.Freshness.Select(entry => entry.Source).Should().Equal(SourceKind.Municipalities, SourceKind.CitySectors, SourceKind.ToleranceSectors);
		result.Value.EntityTag.Should().MatchRegex("^\"[0-9a-f]{32}\"$");
	}

	/// <summary>
	/// Verifies that the entity tag is stable while the makes are unpublished and changes once they are published.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheMakesArePublishedLater_ShouldChangeTheEntityTag()
	{
		var (first, second, third) = (DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());
		var handler = new GetReferenceDataQueryHandler(reader);
		GivenPublished(first, second, third, DatasetSnapshotId.New());
		GivenMakesNeverPublished();
		var before = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;
		var again = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value.EntityTag;
		GivenPublished(first, second, third, DatasetSnapshotId.New());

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
		GivenPublished(DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());
		_ = reader.ReadCitySectorsAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<SectorDefinition>([], []));

		var result = await new GetReferenceDataQueryHandler(reader).Handle(new GetReferenceDataQuery(), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be("parking-data-stale");
		result.Error.Message.Should().Contain("CitySectors");
	}
	#endregion

	#region Low-Emission Zone Tests
	/// <summary>
	/// Verifies that unpublished low-emission zone rules are no rules and no freshness entry, and that publishing them puts them in
	/// the answer and changes the entity tag, as publishing them again does.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenTheZoneRulesArePublished_ShouldCarryThemAndChangeTheEntityTag()
	{
		var handler = new GetReferenceDataQueryHandler(reader);
		GivenPublished(DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New(), DatasetSnapshotId.New());
		var without = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value;
		GivenZoneRules(DatasetSnapshotId.New());
		var with = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value;
		GivenZoneRules(DatasetSnapshotId.New());

		var again = (await handler.Handle(new GetReferenceDataQuery(), CancellationToken.None)).Value;

		without.Rows[0].LowEmissionZone.Should().BeNull();
		without.Freshness.Should().NotContain(entry => entry.Source == SourceKind.LowEmissionZoneRules);
		with.Rows[0].LowEmissionZone!.ReadOn.Should().Be(new DateOnly(2026, 12, 28));
		with.Rows[0].LowEmissionZone!.Rules.Should().ContainSingle();
		with.Freshness.Should().Contain(entry => entry.Source == SourceKind.LowEmissionZoneRules);
		with.EntityTag.Should().NotBe(without.EntityTag);
		again.EntityTag.Should().NotBe(with.EntityTag);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the reader answer one published rule of the low-emission zone.
	/// </summary>
	/// <param name="snapshot">The snapshot of the rules.</param>
	private void GivenZoneRules(DatasetSnapshotId snapshot)
	{
		var entry = new LowEmissionRuleEntry(new DateOnly(2026, 12, 28), new LowEmissionRule(LowEmissionFuelGroup.Diesel, LowEmissionStep.Euro6, true, new DateOnly(2027, 12, 31)));
		_ = reader.ReadLowEmissionZoneRulesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<LowEmissionRuleEntry>([entry], [PublishedDataTestData.ReadOf("region", snapshot, PublishedDataTestData.Now.AddHours(-1))]));
	}

	/// <summary>
	/// Makes the reader answer that the vehicle makes were never published.
	/// </summary>
	private void GivenMakesNeverPublished()
	{
		_ = reader.ReadVehicleMakesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<VehicleMakeEntry>([], []));
	}

	/// <summary>
	/// Makes the reader answer one published set per source, each from the given snapshot.
	/// </summary>
	/// <param name="municipalities">The snapshot of the municipalities.</param>
	/// <param name="citySectors">The snapshot of the City sectors.</param>
	/// <param name="toleranceSectors">The snapshot of the tolerance sectors.</param>
	/// <param name="vehicleMakes">The snapshot of the vehicle makes.</param>
	private void GivenPublished(DatasetSnapshotId municipalities, DatasetSnapshotId citySectors, DatasetSnapshotId toleranceSectors, DatasetSnapshotId vehicleMakes)
	{
		var moment = PublishedDataTestData.Now.AddHours(-1);
		_ = reader.ReadLowEmissionZoneRulesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>()).Returns(new PublishedRows<LowEmissionRuleEntry>([], []));
		var municipality = new Municipality("ixelles", "Ixelles", "Elsene", "IXELLES", MunicipalityKind.Mailles, [], [], null);
		var sector = new SectorDefinition("louise", "Louise", "Louiza", null, null, [], [], []);
		_ = reader.ReadMunicipalitiesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<Municipality>([municipality], [PublishedDataTestData.ReadOf("region", municipalities, moment)]));
		_ = reader.ReadCitySectorsAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<SectorDefinition>([sector], [PublishedDataTestData.ReadOf("region", citySectors, moment)]));
		_ = reader.ReadToleranceSectorsAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<SectorDefinition>([sector], [PublishedDataTestData.ReadOf("region", toleranceSectors, moment)]));
		_ = reader.ReadVehicleMakesAsync(Arg.Any<DataQuery>(), Arg.Any<CancellationToken>())
			.Returns(new PublishedRows<VehicleMakeEntry>([new VehicleMakeEntry("renault", "Renault", ["Renault SA"])], [PublishedDataTestData.ReadOf("region", vehicleMakes, moment)]));
	}
	#endregion
}
