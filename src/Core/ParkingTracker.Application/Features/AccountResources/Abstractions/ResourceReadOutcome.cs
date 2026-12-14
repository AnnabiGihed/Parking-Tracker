namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What a read of an account resource answered (ADR-0043): the document, "unchanged" for a matching entity tag, or "none".
/// </summary>
public enum ResourceReadOutcome
{
	/// <summary>
	/// The server sent the document with its revision (200).
	/// </summary>
	Found = 0,

	/// <summary>
	/// The revision the phone holds is still current (304).
	/// </summary>
	NotModified = 1,

	/// <summary>
	/// The account has no such resource (404).
	/// </summary>
	NotFound = 2,
}
