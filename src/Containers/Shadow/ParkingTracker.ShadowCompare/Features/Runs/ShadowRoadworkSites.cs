using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.PublishedDecisions;
using ParkingTracker.ShadowCompare.Features.Engines;
using ParkingTracker.ShadowCompare.Features.Points;

namespace ParkingTracker.ShadowCompare.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Chooses, at run time, a few current roadworks sites inside the Bruxelles box as extra points, because the works change from
///              day to day and a committed list cannot name them. The published works are read in tiles the size of one answer; the sites
///              are the first point of each work, taken in rotation with the clock. A tile that cannot be read adds no site.
/// </summary>
public static class ShadowRoadworkSites
{
	#region Constants
	/// <summary>
	/// The height of a tile, in degrees of latitude, within the most one answer allows.
	/// </summary>
	private const double TileLatitude = 0.04;

	/// <summary>
	/// The width of a tile, in degrees of longitude, within the most one answer allows.
	/// </summary>
	private const double TileLongitude = 0.065;
	#endregion

	#region Public Methods
	/// <summary>
	/// Chooses the sites.
	/// </summary>
	/// <param name="ports">The published-data ports.</param>
	/// <param name="count">How many sites to choose at most.</param>
	/// <param name="now">The moment of the run.</param>
	/// <param name="cancellationToken">Cancels the reading.</param>
	/// <returns>The sites as points, without a sector.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="ports"/> is <see langword="null"/>.</exception>
	public static async Task<IReadOnlyList<ShadowPoint>> ChooseAsync(PublishedDataPorts ports, int count, DateTimeOffset now, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(ports);
		if (count <= 0)
		{
			return [];
		}

		var sites = new List<ShadowPoint>();
		for (var south = ShadowPointCatalog.MinimumLatitude; south < ShadowPointCatalog.MaximumLatitude; south += TileLatitude)
		{
			for (var west = ShadowPointCatalog.MinimumLongitude; west < ShadowPointCatalog.MaximumLongitude; west += TileLongitude)
			{
				var read = await ports.GetWorksAsync(new GeoBox(south, west, south + TileLatitude, west + TileLongitude), now, cancellationToken).ConfigureAwait(false);
				if (read.IsFailure)
				{
					continue;
				}

				foreach (var work in read.Value.Where(item => item.Points is { Count: > 0 }))
				{
					var point = work.Points![0];
					var inside = point.Latitude is >= ShadowPointCatalog.MinimumLatitude and <= ShadowPointCatalog.MaximumLatitude
						&& point.Longitude is >= ShadowPointCatalog.MinimumLongitude and <= ShadowPointCatalog.MaximumLongitude;
					if (inside)
					{
						sites.Add(new ShadowPoint(string.Empty, work.Title, point.Latitude, point.Longitude, null));
					}
				}
			}
		}

		var ordered = sites.DistinctBy(site => (site.Latitude, site.Longitude)).OrderBy(site => site.Latitude).ThenBy(site => site.Longitude).ThenBy(site => site.Description, StringComparer.Ordinal).ToList(); // the position comes first because a site may have no title
		if (ordered.Count == 0)
		{
			return [];
		}

		var start = (int)(ShadowSchedule.HoursSinceEpoch(now) % ordered.Count);
		var chosen = new List<ShadowPoint>();
		for (var index = 0; index < Math.Min(count, ordered.Count); index++)
		{
			chosen.Add(ordered[(start + index) % ordered.Count] with { Id = $"works-{index + 1}" });
		}

		return chosen;
	}
	#endregion
}
