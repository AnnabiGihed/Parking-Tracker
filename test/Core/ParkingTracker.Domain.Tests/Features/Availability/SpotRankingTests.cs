using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SpotRanking"/>: spots on available segments come first, the order inside each group stays the
///              order of the search, and without available segments the list is unchanged.
/// </summary>
public sealed class SpotRankingTests
{
	#region AvailableFirst Tests
	/// <summary>
	/// Verifies that an available spot moves ahead of nearer ones and the other spots keep their order.
	/// </summary>
	[Fact]
	public void AvailableFirst_OneAvailable_ShouldMoveItAheadAndKeepTheRest()
	{
		var spots = new[] { Spot("a", 10, "k1"), Spot("b", 20, "k2"), Spot("c", 30, "k3"), Spot("d", 40, null) };

		var ranked = SpotRanking.AvailableFirst(spots, new HashSet<string>(["k3"], StringComparer.Ordinal));

		ranked.Select(spot => spot.Street).Should().Equal("c", "a", "b", "d");
	}

	/// <summary>
	/// Verifies that without available segments the order is exactly that of the search.
	/// </summary>
	[Fact]
	public void AvailableFirst_NoneAvailable_ShouldKeepTheOrder()
	{
		var spots = new[] { Spot("a", 10, "k1"), Spot("b", 20, "k2") };

		SpotRanking.AvailableFirst(spots, new HashSet<string>(StringComparer.Ordinal)).Select(spot => spot.Street).Should().Equal("a", "b");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a free spot.
	/// </summary>
	/// <param name="street">The street, which names the spot in the assertions.</param>
	/// <param name="metres">The distance.</param>
	/// <param name="segment">The segment key, or <see langword="null"/>.</param>
	/// <returns>The spot.</returns>
	private static FreeSpot Spot(string street, double metres, string? segment) => new(new GeoPoint(50.8, 4.3), metres, street, "IXELLES", street, segment);
	#endregion
}
