using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Application.Features.ClientConfig.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the phone knows of its configuration at one moment: the oldest app version the server still accepts and the maximum
///              age of each source (architecture 5.7). The data source is always the API (ADR-0043), so the snapshot holds no mode. It is
///              immutable, so a reader keeps a consistent view while a refresh replaces it. <see cref="Default"/> is what a build uses before
///              any answer of the server: no minimum version and the maximum ages of <see cref="FreshnessPolicy.Default"/>.
/// </summary>
/// <param name="MinimumAppVersion">The oldest app version that may run; <c>0.0.0</c> for none.</param>
/// <param name="MaximumAges">The maximum age of the data of each source, keyed by the name of the source (<see cref="SourceKind"/>).</param>
/// <param name="Availability"><see langword="true"/> while the server runs spot availability (ADR-0045); <see langword="false"/> before any answer and for an answer that lacks the field.</param>
/// <param name="CityDocumentsWanted">The addresses of the City documents the server asks this phone to deliver (ADR-0053), or <see langword="null"/> for none; kept in memory only.</param>
/// <param name="OccupiedSpaces"><see langword="true"/> while the server shows occupied parking spaces (ADR-0054); <see langword="false"/> before any answer and for an answer that lacks the field.</param>
/// <param name="CarSharing">Whether a car can be shared with a second account (ADR-0058).</param>
public sealed record ClientConfigSnapshot(Version MinimumAppVersion, IReadOnlyDictionary<string, TimeSpan> MaximumAges, bool Availability = false, IReadOnlyList<string>? CityDocumentsWanted = null, bool OccupiedSpaces = false, bool CarSharing = false)
{
	#region Static Instances
	/// <summary>
	/// The configuration of a build that has not heard from the server.
	/// </summary>
	public static readonly ClientConfigSnapshot Default = new(
		new Version(0, 0, 0),
		FreshnessPolicy.Default.MaximumAges.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value, StringComparer.Ordinal));
	#endregion
}
