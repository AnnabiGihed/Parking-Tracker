using System.Collections.ObjectModel;
using ParkingTracker.Domain.Features.CoverageAreas.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The maximum age of every source, measured from its last successful verification, beyond which a dataset never
///              serves a decision. It is loaded from configuration and validated at start: every source has a positive age, so an
///              omission fails the host instead of serving data for ever.
/// </summary>
public sealed class FreshnessPolicy
{
	#region Static Instances
	/// <summary>
	/// The maximum age of the daily layers: a day plus the length of the refresh window and a retry.
	/// </summary>
	public static readonly TimeSpan DailyMaximumAge = TimeSpan.FromHours(36);

	/// <summary>
	/// The maximum age of the roadworks, refreshed hourly.
	/// </summary>
	public static readonly TimeSpan RoadworksMaximumAge = TimeSpan.FromHours(3);

	/// <summary>
	/// The maximum age of the City documents, checked once a month: the month and two weeks, in which a person can act on a failed
	/// check before every answer in the City stops (ADR-0052).
	/// </summary>
	public static readonly TimeSpan CityDocumentsMaximumAge = TimeSpan.FromDays(45);

	/// <summary>
	/// The maximum age of the car parks, the charging points and the municipality outlines: the first two only feed map layers, and
	/// the outlines change rarely, so a failed night must not stop every box answer.
	/// </summary>
	public static readonly TimeSpan MapLayerMaximumAge = TimeSpan.FromDays(7);

	/// <summary>
	/// The maximum age of the reference data (municipalities, City sectors, tolerance sectors, vehicle makes, low-emission zone rules): they change a few times a year and
	/// are published from seed files or after a review, so no age makes them stale in practice (ADR-0043). The answer carries
	/// its <c>asOf</c> instead.
	/// </summary>
	public static readonly TimeSpan ReferenceDataMaximumAge = TimeSpan.FromDays(3650);

	/// <summary>
	/// The maximum age of the car models, rebuilt monthly from the RDW register: a month plus a month's worth of failed runs (ADR-0048).
	/// The answer carries its <c>asOf</c>; a model list that is old only costs the user a model to type.
	/// </summary>
	public static readonly TimeSpan VehicleModelsMaximumAge = TimeSpan.FromDays(62);

	/// <summary>
	/// The policy of the architecture: 36 hours for the daily layers, 3 hours for roadworks, 45 days for the City documents, 7
	/// days for car parks, chargers and the municipality outlines, and 62 days for the car models.
	/// </summary>
	public static readonly FreshnessPolicy Default = new(new Dictionary<SourceKind, TimeSpan>
	{
		[SourceKind.Zones] = DailyMaximumAge,
		[SourceKind.Spaces] = DailyMaximumAge,
		[SourceKind.Mailles] = DailyMaximumAge,
		[SourceKind.AddressPoints] = DailyMaximumAge,
		[SourceKind.Rules] = DailyMaximumAge,
		[SourceKind.Works] = RoadworksMaximumAge,
		[SourceKind.CarParks] = MapLayerMaximumAge,
		[SourceKind.Chargers] = MapLayerMaximumAge,
		[SourceKind.CityDocuments] = CityDocumentsMaximumAge,
		[SourceKind.AreaOutlines] = MapLayerMaximumAge,
		[SourceKind.Municipalities] = ReferenceDataMaximumAge,
		[SourceKind.CitySectors] = ReferenceDataMaximumAge,
		[SourceKind.ToleranceSectors] = ReferenceDataMaximumAge,
		[SourceKind.VehicleMakes] = ReferenceDataMaximumAge,
		[SourceKind.VehicleModels] = VehicleModelsMaximumAge,
		[SourceKind.LowEmissionZoneRules] = ReferenceDataMaximumAge,
	});
	#endregion

	#region Fields
	/// <summary>
	/// The maximum age of each source, a copy no caller can change.
	/// </summary>
	private readonly ReadOnlyDictionary<SourceKind, TimeSpan> maximumAges;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the maximum age of each source.
	/// </summary>
	public IReadOnlyDictionary<SourceKind, TimeSpan> MaximumAges => maximumAges;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FreshnessPolicy"/> class.
	/// </summary>
	/// <param name="maximumAges">The checked maximum ages.</param>
	private FreshnessPolicy(IDictionary<SourceKind, TimeSpan> maximumAges)
	{
		this.maximumAges = new ReadOnlyDictionary<SourceKind, TimeSpan>(new Dictionary<SourceKind, TimeSpan>(maximumAges));
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates a policy from configuration.
	/// </summary>
	/// <param name="maximumAges">The maximum age of each source.</param>
	/// <returns>The policy, or a <see cref="CoverageAreaErrors.FreshnessPolicyInvalid"/> failure when a source is absent or has an
	/// age that is not positive.</returns>
	public static Result<FreshnessPolicy> Create(IReadOnlyDictionary<SourceKind, TimeSpan>? maximumAges)
	{
		if (maximumAges is null || !Enum.GetValues<SourceKind>().All(source => maximumAges.TryGetValue(source, out var age) && age > TimeSpan.Zero))
		{
			return Result.Failure<FreshnessPolicy>(CoverageAreaErrors.FreshnessPolicyInvalid);
		}

		return new FreshnessPolicy(maximumAges.ToDictionary(pair => pair.Key, pair => pair.Value));
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Reads the maximum age of a source.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <returns>The maximum age.</returns>
	public TimeSpan MaximumAgeOf(SourceKind source) => maximumAges[source];
	#endregion
}
