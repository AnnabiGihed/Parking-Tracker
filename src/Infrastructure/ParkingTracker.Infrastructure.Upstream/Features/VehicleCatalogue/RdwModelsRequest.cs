using System.Globalization;

namespace ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The one request that lists the car models of the RDW register (ADR-0048): a SoQL aggregate on the dataset of the
///              registered vehicles that counts the passenger cars of each make and model, keeps the models with at least
///              <see cref="MinimumRegistrations"/> cars, and gives the first and last date of first registration. The order is fixed and the
///              limit is explicit, because the service cuts an answer silently at its default limit; a download that gets
///              <see cref="RowLimit"/> rows or more must be refused, not published.
/// </summary>
public static class RdwModelsRequest
{
	#region Constants
	/// <summary>
	/// The name of the header that carries the optional application token of the service, which raises its rate limit.
	/// </summary>
	public const string AppTokenHeader = "X-App-Token"; // not-user-text: the name of an HTTP header, never shown

	/// <summary>
	/// The number of rows asked for; an answer that reaches it may have been cut.
	/// </summary>
	public const int RowLimit = 50_000;

	/// <summary>
	/// The fewest cars a make and model needs to be listed, which leaves out the one-off imports and prototypes of the register.
	/// </summary>
	public const int MinimumRegistrations = 50;

	/// <summary>
	/// The address of the dataset of the registered vehicles, a public-domain dataset of the RDW.
	/// </summary>
	private const string DatasetAddress = "https://opendata.rdw.nl/resource/m9d7-ebf2.json"; // not-user-text: address of the data source, never shown
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the address of the request, with every parameter value encoded.
	/// </summary>
	/// <returns>The absolute address.</returns>
	public static string Address()
	{
		var parameters = new (string Name, string Value)[]
		{
			("$select", "merk,handelsbenaming,count(*) as n,min(datum_eerste_toelating) as first,max(datum_eerste_toelating) as last"), // not-user-text: SoQL select clause of the data source, never shown
			("$where", "voertuigsoort='Personenauto'"),
			("$group", "merk,handelsbenaming"),
			("$having", $"count(*)>={MinimumRegistrations}"),
			("$order", "merk,handelsbenaming"),
			("$limit", RowLimit.ToString(CultureInfo.InvariantCulture)),
		};
		return $"{DatasetAddress}?{string.Join('&', parameters.Select(parameter => $"{parameter.Name}={Uri.EscapeDataString(parameter.Value)}"))}";
	}
	#endregion
}
