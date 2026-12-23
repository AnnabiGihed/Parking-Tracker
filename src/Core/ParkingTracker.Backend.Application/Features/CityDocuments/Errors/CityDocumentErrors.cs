using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CityDocuments.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the delivery of the City documents (ADR-0053). Codes are stable and dotted.
/// </summary>
public static class CityDocumentErrors
{
	#region Static Instances
	/// <summary>
	/// The address is not one of the documents the server expects.
	/// </summary>
	public static readonly Error UnknownAddress = new("CityDocument.Address.Unknown", "The address is not one of the expected City documents.");

	/// <summary>
	/// The body does not start like a PDF.
	/// </summary>
	public static readonly Error NotAPdf = new("CityDocument.Content.NotAPdf", "The content is not a PDF document.");
	#endregion
}
