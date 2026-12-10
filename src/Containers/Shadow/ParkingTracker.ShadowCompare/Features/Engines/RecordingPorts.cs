using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Addresses;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Mailles;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Works;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ShadowCompare.Features.Engines;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Passes the source ports of one engine on and records the message of every failure it saw. The two engines word a failure
///              differently (the upstream clients and the API do), so the comparison masks the recorded messages before it compares
///              the texts, the way the parity tests replace the messages of the unpublished sources.
/// </summary>
public sealed class RecordingPorts : IParkingBrusselsClient, IAddressPointsClient, IParkingRulesClient, IMobilityLayersClient, ICityDocumentsClient
{
	#region Fields
	/// <summary>
	/// The zone, space and sector port.
	/// </summary>
	private readonly IParkingBrusselsClient zones;

	/// <summary>
	/// The address port.
	/// </summary>
	private readonly IAddressPointsClient addresses;

	/// <summary>
	/// The paid hours port.
	/// </summary>
	private readonly IParkingRulesClient rules;

	/// <summary>
	/// The roadworks, car park and charger port.
	/// </summary>
	private readonly IMobilityLayersClient layers;

	/// <summary>
	/// The City documents port.
	/// </summary>
	private readonly ICityDocumentsClient documents;

	/// <summary>
	/// The recorded failure messages.
	/// </summary>
	private readonly List<string> failures = [];
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RecordingPorts"/> class.
	/// </summary>
	/// <param name="zones">The zone, space and sector port.</param>
	/// <param name="addresses">The address port.</param>
	/// <param name="rules">The paid hours port.</param>
	/// <param name="layers">The roadworks, car park and charger port.</param>
	/// <param name="documents">The City documents port.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RecordingPorts(IParkingBrusselsClient zones, IAddressPointsClient addresses, IParkingRulesClient rules, IMobilityLayersClient layers, ICityDocumentsClient documents)
	{
		ArgumentNullException.ThrowIfNull(zones);
		ArgumentNullException.ThrowIfNull(addresses);
		ArgumentNullException.ThrowIfNull(rules);
		ArgumentNullException.ThrowIfNull(layers);
		ArgumentNullException.ThrowIfNull(documents);
		this.zones = zones;
		this.addresses = addresses;
		this.rules = rules;
		this.layers = layers;
		this.documents = documents;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the messages of the failures seen so far.
	/// </summary>
	public IReadOnlyList<string> Failures => failures;
	#endregion

	#region IParkingBrusselsClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<ZoneSurface>>> GetZonesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Note(await zones.GetZonesAsync(box, cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<ReservedSpace>>> GetSpacesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Note(await zones.GetSpacesAsync(box, cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<SectorMaille>>> GetMaillesAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Note(await zones.GetMaillesAsync(box, cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<MailleOption>>> GetMailleOptionsAsync(CancellationToken cancellationToken)
	{
		return Note(await zones.GetMailleOptionsAsync(cancellationToken).ConfigureAwait(false));
	}
	#endregion

	#region IAddressPointsClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<AddressPoint>>> GetAddressPointsAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Note(await addresses.GetAddressPointsAsync(box, cancellationToken).ConfigureAwait(false));
	}
	#endregion

	#region IParkingRulesClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyDictionary<string, ParkingRule>>> GetRulesAsync(string? code, DateTimeOffset now, CancellationToken cancellationToken)
	{
		return Note(await rules.GetRulesAsync(code, now, cancellationToken).ConfigureAwait(false));
	}
	#endregion

	#region IMobilityLayersClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<WorkItem>>> GetWorksAsync(GeoBox box, DateTimeOffset now, CancellationToken cancellationToken)
	{
		return Note(await layers.GetWorksAsync(box, now, cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<CarPark>>> GetCarParksAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Note(await layers.GetCarParksAsync(box, cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<ChargingPoint>>> GetChargersAsync(GeoBox box, CancellationToken cancellationToken)
	{
		return Note(await layers.GetChargersAsync(box, cancellationToken).ConfigureAwait(false));
	}
	#endregion

	#region ICityDocumentsClient Implementation
	/// <inheritdoc />
	public async Task<Result<DocumentHeaders>> GetHeadersAsync(string url, CancellationToken cancellationToken)
	{
		return Note(await documents.GetHeadersAsync(url, cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc />
	public async Task<Result<DownloadedDocument>> DownloadAsync(string url, CancellationToken cancellationToken)
	{
		return Note(await documents.DownloadAsync(url, cancellationToken).ConfigureAwait(false));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Records the message of a failed result.
	/// </summary>
	/// <typeparam name="TValue">The type of the value.</typeparam>
	/// <param name="result">The result.</param>
	/// <returns>The same result.</returns>
	private Result<TValue> Note<TValue>(Result<TValue> result)
	{
		if (result.IsFailure)
		{
			failures.Add(result.Error.Message);
		}

		return result;
	}
	#endregion
}
