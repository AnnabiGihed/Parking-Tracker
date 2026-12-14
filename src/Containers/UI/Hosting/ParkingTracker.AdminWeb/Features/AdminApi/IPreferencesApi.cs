using ParkingTracker.Contracts.Features.Accounts;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences endpoint of the API (<c>me/preferences</c>) as the admin app uses it: the language stored with the account
///              is read once at sign-in and written when the admin picks another one. Both calls take the access token as an argument,
///              because they run where no circuit exists (the sign-in callback and a form post), and carry the visitor's address.
/// </summary>
public interface IPreferencesApi
{
	#region Methods
	/// <summary>
	/// Reads the preferences of the account of an access token.
	/// </summary>
	/// <param name="accessToken">The access token of the session.</param>
	/// <param name="visitorAddress">The address of the visitor, or <see langword="null"/> when unknown.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>The preferences (the language is <see langword="null"/> when none is stored), or the failure.</returns>
	Task<Result<PreferencesDocument>> GetAsync(string accessToken, string? visitorAddress, CancellationToken cancellationToken);

	/// <summary>
	/// Stores the language of the account of an access token.
	/// </summary>
	/// <param name="accessToken">The access token of the session.</param>
	/// <param name="language">The language code: <c>en</c>, <c>fr</c> or <c>nl</c>.</param>
	/// <param name="visitorAddress">The address of the visitor, or <see langword="null"/> when unknown.</param>
	/// <param name="cancellationToken">A token to cancel the call.</param>
	/// <returns>Success when the API answered 204, else the failure.</returns>
	Task<Result> SaveLanguageAsync(string accessToken, string language, string? visitorAddress, CancellationToken cancellationToken);
	#endregion
}
