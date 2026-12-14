using ParkingTracker.Application.Features.MapLayers.Queries.GetMapLayers;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.MapLayers;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Writes why a map layer could not be read, in the language of the phone, from the layer name and the error code of the failure. The message of the error is wording for the log and is never shown (ADR-0044).
/// </summary>
public static class MapFailureTexts
{
	#region Public Methods
	/// <summary>
	/// Writes the failure of one layer as the layer name and the reason.
	/// </summary>
	/// <param name="layer">The name of the layer, as in <see cref="MapLayersViewModel"/> and <see cref="GetMapLayersResponse"/>.</param>
	/// <param name="errorCode">The code of the error, such as <c>Mobility.Timeout</c> or <c>ParkingApi.Stale</c>.</param>
	/// <returns>The text, for example "Car parks: unavailable".</returns>
	public static string Describe(string layer, string errorCode)
	{
		return $"{LayerName(layer)}: {Reason(errorCode)}";
	}

	/// <summary>
	/// Writes the reason that an error code stands for: the part after the last dot is the kind of failure.
	/// </summary>
	/// <param name="errorCode">The code of the error.</param>
	/// <returns>The text of the reason; "unavailable" for any code that is not a known kind.</returns>
	public static string Reason(string errorCode)
	{
		var kind = errorCode[(errorCode.LastIndexOf('.') + 1)..];
		return kind switch
		{
			"Stale" => MapTexts.FailureStale,
			"Timeout" => MapTexts.FailureTimeout,
			"BadResponse" => MapTexts.FailureBadResponse,
			_ => MapTexts.FailureUnavailable,
		};
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Gets the name of a layer as the layers sheet writes it.
	/// </summary>
	/// <param name="layer">The name of the layer.</param>
	/// <returns>The text of the layer; the streets text for the layer of the areas on the card and for an unknown name.</returns>
	private static string LayerName(string layer)
	{
		return layer switch
		{
			GetMapLayersResponse.SpacesLayer => MapTexts.LayerSpacesName,
			GetMapLayersResponse.WorksLayer => MapTexts.LayerWorksName,
			GetMapLayersResponse.CarParksLayer => MapTexts.LayerCarParksName,
			GetMapLayersResponse.ChargersLayer => MapTexts.LayerChargersName,
			_ => MapTexts.LayerStreetsName,
		};
	}
	#endregion
}
