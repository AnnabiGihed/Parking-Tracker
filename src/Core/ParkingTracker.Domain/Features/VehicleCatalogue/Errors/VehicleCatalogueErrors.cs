using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.VehicleCatalogue.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the vehicle catalogue; each code is stable and dotted.
/// </summary>
public static class VehicleCatalogueErrors
{
	#region Static Instances
	/// <summary>
	/// A catalogue variant id is not <c>v1-</c> followed by 16 lower-case hexadecimal characters.
	/// </summary>
	public static readonly Error VariantIdInvalid = new("VehicleCatalogue.VariantId.Invalid", "The vehicle variant id is not valid.");
	#endregion

	#region Factory Methods
	/// <summary>
	/// Builds the error for curated makes in which one code is listed twice.
	/// </summary>
	/// <param name="code">The code that is listed twice.</param>
	/// <returns>The error, coded <c>VehicleCatalogue.MakeCode.Duplicate</c>.</returns>
	public static Error MakeCodeDuplicate(string code) => new("VehicleCatalogue.MakeCode.Duplicate", $"The make code '{code}' is listed twice."); // not-user-text: the message of the error, for the log of the data check; never shown to a user

	/// <summary>
	/// Builds the error for curated makes in which one alias leads to two different make codes.
	/// </summary>
	/// <param name="key">The text key that leads to both codes.</param>
	/// <param name="firstCode">The code that claimed the key first.</param>
	/// <param name="secondCode">The code that claims it again.</param>
	/// <returns>The error, coded <c>VehicleCatalogue.MakeAlias.Ambiguous</c>.</returns>
	public static Error MakeAliasAmbiguous(string key, string firstCode, string secondCode)
	{
		return new Error("VehicleCatalogue.MakeAlias.Ambiguous", $"The make alias '{key}' leads to both '{firstCode}' and '{secondCode}'.");
	}
	#endregion
}
