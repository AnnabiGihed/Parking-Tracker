using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects.Validity;
using ParkingTracker.Domain.Features.Sectors.Services;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.OfficialLists;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.Services.Deciders;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Surfaces;
using ParkingTracker.Domain.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Domain.Tests.Features.SpotDecisions.Services.Deciders;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="AreaDecider"/>: which sources an area needs, when a free-spot search makes sense, how
///              surfaces are picked and how the nearest covered spots are chosen.
/// </summary>
public sealed class AreaDeciderTests
{
	#region Test Infrastructure
	/// <summary>
	/// Creates the status of a covered street surface at the given distance north.
	/// </summary>
	/// <param name="street">Street name of the surface.</param>
	/// <param name="northMetres">Distance north of the reference point in metres.</param>
	/// <param name="id">Identifier of the surface.</param>
	/// <returns>Surface status.</returns>
	private static SurfaceStatus Covered(string street, double northMetres, string id)
	{
		var center = new GeoPoint(ZoneBuilder.Here.Latitude + (northMetres / 111320), ZoneBuilder.Here.Longitude);
		return new SurfaceStatus(ZoneBuilder.Surface(street, 4, center: center, halfSideMetres: 5, id: id), null, "green", SurfaceKind.Covered, null, []);
	}
	#endregion

	#region Source Need Tests
	/// <summary>
	/// Verifies that only area-based cards, or cards with border zones, need the sector areas.
	/// </summary>
	/// <param name="kind">The municipality kind.</param>
	/// <param name="withBorderZone">Whether the card has a border zone.</param>
	/// <param name="expected">Whether the areas are needed.</param>
	[Theory]
	[InlineData(MunicipalityKind.Mailles, false, true)]
	[InlineData(MunicipalityKind.Whole, true, true)]
	[InlineData(MunicipalityKind.Whole, false, false)]
	public void NeedsMailles_ByKindAndBorderZones_ShouldMatchTheCard(MunicipalityKind kind, bool withBorderZone, bool expected)
	{
		var context = ZoneBuilder.Context(kind, ZoneBuilder.Card(lims: withBorderZone ? ["LIM1"] : null));

		AreaDecider.NeedsMailles(context).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that house numbers are not needed without a street-list sector.
	/// </summary>
	[Fact]
	public void NeedsAddresses_StreetsKindWithoutSector_ShouldBeFalse()
	{
		AreaDecider.NeedsAddresses(ZoneBuilder.Context(MunicipalityKind.Streets)).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a free-spot search needs a valid card and says why not; a flagged official list only counts for municipalities with a sector.
	/// </summary>
	[Fact]
	public void SearchProblem_ByCardAndList_ShouldGiveTheReasonOrNull()
	{
		var valid = ZoneBuilder.Context(MunicipalityKind.Whole);
		var flagged = valid with { OfficialList = OfficialListStatus.CouldNotCheck("down", DateTimeOffset.UnixEpoch) };
		var expired = valid with { Card = new ParkingCard("test", null, new CardPeriod(null, new DateOnly(2026, 1, 1)), [], [], []) };
		var today = new DateOnly(2026, 11, 17);

		AreaDecider.SearchProblem(valid, today).Should().BeNull();
		AreaDecider.SearchProblem(expired, today).Should().Be(CardState.Evaluate(expired.Card.Period, today).Reason).And.Be(DecisionReason.Of(ReasonCode.CardExpired, ReasonArgument.Date("2026-01-01")));
		AreaDecider.SearchProblem(valid with { Card = null }, today).Should().Be(DecisionReason.Of(ReasonCode.NoCard));
		AreaDecider.SearchProblem(flagged, today).Should().BeNull("a street-list problem only counts when the municipality has a sector");
	}

	/// <summary>
	/// Verifies that a street-list problem of a municipality with a sector is the reason the search cannot run.
	/// </summary>
	[Fact]
	public void SearchProblem_ListProblemWithSector_ShouldGiveTheProblem()
	{
		var definition = new SectorDefinition("test", "Test", "Test", "bruxelles", null, [], [new SectorStreet("Rue Test", "Test straat", "1-9", "2-8", null, true)], []);
		var sector = SectorModel.Build(definition).Value;
		var flagged = new DecisionContext(ZoneBuilder.Card(), ZoneBuilder.Municipality(MunicipalityKind.Streets, "BRUXELLES"), sector, OfficialListStatus.CouldNotCheck("down", DateTimeOffset.UnixEpoch));

		var problem = AreaDecider.SearchProblem(flagged, new DateOnly(2026, 11, 17));

		problem.Should().Be(DecisionReason.Of(ReasonCode.OfficialListUnverified)).And.Be(flagged.ListProblem);
	}
	#endregion

	#region Free Spot Tests
	/// <summary>
	/// Verifies that spots are ordered by distance, one per street, none within 3 m, and limited to the count.
	/// </summary>
	[Fact]
	public void FindFreeSpots_Surfaces_ShouldPickTheNearestPerStreetAwayFromTheOrigin()
	{
		SurfaceStatus[] surfaces =
		[
			Covered("Rue Ici", 0, "1"),
			Covered("Rue Proche", 30, "2"),
			Covered("Rue Proche", 40, "3"),
			Covered("Rue Loin", 90, "4"),
			Covered("Rue Plus Loin", 150, "5"),
		];

		var spots = AreaDecider.FindFreeSpots(ZoneBuilder.Here, surfaces, 2);

		spots.Select(spot => spot.Street).Should().Equal("Rue Proche", "Rue Loin");
		spots[0].Metres.Should().BeInRange(20, 30);
	}

	/// <summary>
	/// Verifies that surfaces that are not covered give no spot.
	/// </summary>
	[Fact]
	public void FindFreeSpots_NoCoveredSurface_ShouldFindNothing()
	{
		var pay = Covered("Rue Payante", 30, "1") with { Kind = SurfaceKind.Pay };

		AreaDecider.FindFreeSpots(ZoneBuilder.Here, [pay]).Should().BeEmpty();
	}
	#endregion
}
