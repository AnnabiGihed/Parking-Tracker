using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Availability.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the spot availability routes (ADR-0045 section 7); each code is stable and dotted, and the API answers it with the
///              status named here. No message holds the body of the request or a segment key.
/// </summary>
public static class AvailabilityErrors
{
	#region Constants
	/// <summary>
	/// The code of the error of a feature that is switched off, which the API answers with 503.
	/// </summary>
	public const string DisabledCode = "Availability.Disabled";

	/// <summary>
	/// The code of the error of an account that did not consent, which the API answers with 403.
	/// </summary>
	public const string ConsentMissingCode = "Availability.Consent.Missing";
	#endregion

	#region Static Instances
	/// <summary>
	/// Spot availability is switched off on the server.
	/// </summary>
	public static readonly Error Disabled = new(DisabledCode, "Spot availability is switched off.");

	/// <summary>
	/// The account did not switch on the sharing of spot availability.
	/// </summary>
	public static readonly Error ConsentMissing = new(ConsentMissingCode, "The account did not consent to share spot availability.");

	/// <summary>
	/// The kind of the event is not one that is offered.
	/// </summary>
	public static readonly Error KindUnsupported = new("Availability.Kind.Unsupported", "The kind is one of Parked and Left.");

	/// <summary>
	/// The segment key is not a known street segment.
	/// </summary>
	public static readonly Error SegmentUnknown = new("Availability.Segment.Unknown", "The segment is not known.");
	#endregion
}
