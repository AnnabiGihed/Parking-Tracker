namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The single write of the parking session that the phone still owes the server (ADR-0043 section 5). Latest wins: a newer change
///              replaces an older pending one, so there is never a queue. It lives in memory only and is lost with the process.
/// </summary>
internal enum PendingWrite
{
	/// <summary>
	/// Nothing is owed.
	/// </summary>
	None = 0,

	/// <summary>
	/// The session in memory is to be written.
	/// </summary>
	Write = 1,

	/// <summary>
	/// The session on the server is to be deleted.
	/// </summary>
	Delete = 2,
}
