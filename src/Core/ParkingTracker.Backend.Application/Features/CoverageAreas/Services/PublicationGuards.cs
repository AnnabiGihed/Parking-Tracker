using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;

namespace ParkingTracker.Backend.Application.Features.CoverageAreas.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Chooses the publication guard of a source (ADR-0011, configurable per source). Every source keeps the default of at
///              most 20 % lost, except the roadworks and events: their count moves every hour, so they may lose up to half between two
///              snapshots, and an empty answer is still refused. The figure is tuned from the counts of the first three days.
/// </summary>
public static class PublicationGuards
{
	#region Constants
	/// <summary>
	/// The largest drop of the works dataset between two snapshots, in percent.
	/// </summary>
	public const int WorksMaximumDropPercent = 50;
	#endregion

	#region Static Instances
	/// <summary>
	/// The guard of the works dataset.
	/// </summary>
	private static readonly PublicationGuard Works = PublicationGuard.Create(WorksMaximumDropPercent).Value;
	#endregion

	#region Public Methods
	/// <summary>
	/// Gets the guard of a source.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The guard of the source.</returns>
	public static PublicationGuard For(SourceKind source)
	{
		return source == SourceKind.Works ? Works : PublicationGuard.Default;
	}
	#endregion
}
