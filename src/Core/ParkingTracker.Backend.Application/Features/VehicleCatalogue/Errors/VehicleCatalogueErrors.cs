using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.VehicleCatalogue.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the vehicle catalogue queries. The code is the problem type of the <c>400</c> answer and the key of its
///              texts in the three languages.
/// </summary>
public static class VehicleCatalogueErrors
{
	#region Constants
	/// <summary>
	/// The code of the error of a make code that is not well formed.
	/// </summary>
	public const string MakeCodeInvalidCode = "VehicleMakeCode.Invalid";

	/// <summary>
	/// The reason a make code is refused, in the error; it never repeats the value.
	/// </summary>
	public const string MakeCodeMessage = "The make code must be lower-case letters and digits, joined by single hyphens."; // not-user-text: the message of the error, never sent; the answer text is in ErrorTexts
	#endregion

	#region Static Instances
	/// <summary>
	/// The make code is not well formed: the caller sends the code of a published make.
	/// </summary>
	public static readonly Error MakeCodeInvalid = new(MakeCodeInvalidCode, MakeCodeMessage);
	#endregion
}
