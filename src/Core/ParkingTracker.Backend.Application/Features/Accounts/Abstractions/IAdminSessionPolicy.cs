using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Backend.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that decides at sign-in whether a session is an admin session (ADR-0038): the account is on the admin allow-list
///              and the Google ID token was issued to an admin client. The decision is stored on the session and kept by every refresh.
/// </summary>
public interface IAdminSessionPolicy
{
	#region Methods
	/// <summary>
	/// Tells whether a sign-in starts an admin session.
	/// </summary>
	/// <param name="subjectHash">The keyed hash of the Google subject of the account.</param>
	/// <param name="audience">The client identifier the ID token was issued to.</param>
	/// <returns><see langword="true"/> when the subject is on the allow-list and the audience is an admin audience.</returns>
	bool IsAdminSession(SubjectHash subjectHash, string audience);
	#endregion
}
