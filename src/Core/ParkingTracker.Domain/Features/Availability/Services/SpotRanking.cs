using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;

namespace ParkingTracker.Domain.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Puts the free spots on segments listed as available first (ADR-0045 section 7). It only reorders spots the search found
///              suitable: the order within each group stays as the search gave it, and no spot is added, removed or changed.
/// </summary>
public static class SpotRanking
{
	#region Public Methods
	/// <summary>
	/// Moves the spots on available segments to the front.
	/// </summary>
	/// <param name="spots">The spots, nearest first.</param>
	/// <param name="availableSegments">The keys of the available segments; none leaves the order as it is.</param>
	/// <returns>The same spots, the available ones first, each group in its original order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="spots"/> or <paramref name="availableSegments"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<FreeSpot> AvailableFirst(IReadOnlyList<FreeSpot> spots, IReadOnlySet<string> availableSegments)
	{
		ArgumentNullException.ThrowIfNull(spots);
		ArgumentNullException.ThrowIfNull(availableSegments);
		return availableSegments.Count == 0
			? spots
			: [.. spots.OrderByDescending(spot => spot.Segment is { } key && availableSegments.Contains(key))];
	}
	#endregion
}
