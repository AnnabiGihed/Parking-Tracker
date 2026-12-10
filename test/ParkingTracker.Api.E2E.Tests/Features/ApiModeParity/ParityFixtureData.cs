using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Api.E2E.Tests.Features.ApiModeParity;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The rows of one recorded scenario as the jobs would publish them: for each source the rows of every recorded
///              answer, read with the shared parsers and joined by feature, or <see langword="null"/> when the source is not
///              published (nothing recorded, or upstream failed). It also lists the sources that failed upstream and turns the
///              failure texts of both runs into one, which is the only text difference the API-mode suite accepts.
/// </summary>
internal sealed class ParityFixtureData
{
	#region Constants
	/// <summary>
	/// The text both failure messages are replaced with.
	/// </summary>
	public const string FailurePlaceholder = "<failure>";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the street surfaces, or <see langword="null"/> when not published.
	/// </summary>
	public IReadOnlyList<ZoneSurface>? Zones { get; set; }

	/// <summary>
	/// Gets or sets the reserved spaces, or <see langword="null"/> when not published.
	/// </summary>
	public IReadOnlyList<ReservedSpace>? Spaces { get; set; }

	/// <summary>
	/// Gets or sets the sector mailles, or <see langword="null"/> when not published.
	/// </summary>
	public IReadOnlyList<SectorMaille>? Mailles { get; set; }

	/// <summary>
	/// Gets or sets the address points, or <see langword="null"/> when not published.
	/// </summary>
	public IReadOnlyList<AddressPoint>? AddressPoints { get; set; }

	/// <summary>
	/// Gets or sets the parking rules with their validity, or <see langword="null"/> when not published.
	/// </summary>
	public IReadOnlyList<ParkingRuleEntry>? Rules { get; set; }

	/// <summary>
	/// Gets or sets the roadworks and events with their validity, or <see langword="null"/> when not published.
	/// </summary>
	public IReadOnlyList<WorkEntry>? Works { get; set; }

	/// <summary>
	/// Gets or sets the car parks, or <see langword="null"/> when not published.
	/// </summary>
	public IReadOnlyList<CarPark>? CarParks { get; set; }

	/// <summary>
	/// Gets or sets the charging points, or <see langword="null"/> when not published.
	/// </summary>
	public IReadOnlyList<ChargingPoint>? Chargers { get; set; }

	/// <summary>
	/// Gets or sets the stored City document fingerprints, or <see langword="null"/> when none is published.
	/// </summary>
	public IReadOnlyList<SourceFingerprint>? Documents { get; set; }

	/// <summary>
	/// Gets the sources that failed upstream when the scenario was recorded.
	/// </summary>
	public List<UnpublishedSource> Unpublished { get; } = [];
	#endregion

	#region Public Methods
	/// <summary>
	/// Replaces the failure messages of the unpublished sources, in the upstream and in the API wording, by one placeholder.
	/// </summary>
	/// <param name="text">The text of an answer, or <see langword="null"/>.</param>
	/// <returns>The text with the messages replaced; the text itself when no source is unpublished.</returns>
	public string? Normalise(string? text)
	{
		if (text is null)
		{
			return null;
		}

		var result = text;
		foreach (var source in Unpublished)
		{
			result = result.Replace(source.UpstreamMessage, FailurePlaceholder, StringComparison.Ordinal).Replace(source.ApiMessage, FailurePlaceholder, StringComparison.Ordinal);
		}

		return result;
	}
	#endregion
}
