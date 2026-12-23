using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Reads the occupied spaces from our API (ADR-0054). It keeps nothing: an old answer would show a car that has left.
/// </summary>
internal sealed class OccupiedSpaceClient : IOccupiedSpaceClient
{
	#region Constants
	/// <summary>
	/// The name of the call in the failure messages.
	/// </summary>
	private const string What = "occupied spaces"; // not-user-text: names the call in a failure message for the log
	#endregion

	#region Fields
	/// <summary>
	/// The client of our API, with the sign-in and the language of the app.
	/// </summary>
	private readonly HttpClient http;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceClient"/> class.
	/// </summary>
	/// <param name="http">The client of our API, with the sign-in and the language of the app.</param>
	/// <exception cref="ArgumentNullException"><paramref name="http"/> is <see langword="null"/>.</exception>
	public OccupiedSpaceClient(HttpClient http)
	{
		ArgumentNullException.ThrowIfNull(http);
		this.http = http;
	}
	#endregion

	#region IOccupiedSpaceClient Implementation
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<GeoPoint>>> ReadAsync(GeoBox box, CancellationToken cancellationToken = default)
	{
		var address = string.Create(CultureInfo.InvariantCulture, $"api/v1/occupied-spaces?bbox={box.West:R},{box.South:R},{box.East:R},{box.North:R}");
		try
		{
			using var response = await http.GetAsync(new Uri(address, UriKind.Relative), cancellationToken).ConfigureAwait(false);
			if (!response.IsSuccessStatusCode)
			{
				return Result.Failure<IReadOnlyList<GeoPoint>>(ParkingApiFailures.HttpStatus(What, (int)response.StatusCode));
			}

			var body = await response.Content.ReadFromJsonAsync(OccupiedSpacesJsonContext.Default.OccupiedSpacesResponse, cancellationToken).ConfigureAwait(false);
			return body?.Spaces is { } spaces
				? Result.Success<IReadOnlyList<GeoPoint>>([.. spaces.Select(space => new GeoPoint(space.Latitude, space.Longitude))])
				: Result.Failure<IReadOnlyList<GeoPoint>>(ParkingApiFailures.BadResponse(What));
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return Result.Failure<IReadOnlyList<GeoPoint>>(ParkingApiFailures.TimedOut(What));
		}
		catch (HttpRequestException)
		{
			return Result.Failure<IReadOnlyList<GeoPoint>>(ParkingApiFailures.Unreachable(What));
		}
		catch (JsonException)
		{
			return Result.Failure<IReadOnlyList<GeoPoint>>(ParkingApiFailures.BadResponse(What));
		}
	}
	#endregion
}
