using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Application.Features.ClientConfig.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the phone knows of its configuration at one moment: the data source mode, the oldest app version the server still
///              accepts and the maximum age of each source (architecture 5.7). It is immutable, so a reader keeps a consistent view while
///              a refresh replaces it. <see cref="Default"/> is what a build uses before any answer of the server: <c>Upstream</c>, no
///              minimum version and the maximum ages of <see cref="FreshnessPolicy.Default"/>.
/// </summary>
/// <param name="Mode">The data source mode.</param>
/// <param name="MinimumAppVersion">The oldest app version that may run; <c>0.0.0</c> for none.</param>
/// <param name="MaximumAges">The maximum age of the data of each source, keyed by the name of the source (<see cref="SourceKind"/>).</param>
/// <param name="AccountResources">Whether the server holds the account resources of ADR-0043; the phone moves its data and uses its API stores only then.</param>
public sealed record ClientConfigSnapshot(DataSourceMode Mode, Version MinimumAppVersion, IReadOnlyDictionary<string, TimeSpan> MaximumAges, bool AccountResources = false)
{
	#region Static Instances
	/// <summary>
	/// The configuration of a build that has not heard from the server.
	/// </summary>
	public static readonly ClientConfigSnapshot Default = new(
		DataSourceMode.Upstream,
		new Version(0, 0, 0),
		FreshnessPolicy.Default.MaximumAges.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value, StringComparer.Ordinal));
	#endregion
}
