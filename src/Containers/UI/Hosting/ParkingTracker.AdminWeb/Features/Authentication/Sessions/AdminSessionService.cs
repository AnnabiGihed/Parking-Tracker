using ParkingTracker.AdminWeb.Features.AdminApi;
using ParkingTracker.AdminWeb.Features.Authentication.Tokens;

namespace ParkingTracker.AdminWeb.Features.Authentication.Sessions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IAdminSessionService"/>: it asks the broker for the access token of the session (renewing it when it has
///              expired), sends DELETE sessions/current with it and then drops the entry. A session whose token cannot be had, or an
///              API that does not answer, still ends here: the entry is dropped and the refresh token expires at the API on its own.
/// </summary>
public sealed class AdminSessionService : IAdminSessionService
{
	#region Fields
	/// <summary>
	/// The sessions.
	/// </summary>
	private readonly IAdminSessionStore store;

	/// <summary>
	/// Gives the access token.
	/// </summary>
	private readonly IAdminTokenBroker broker;

	/// <summary>
	/// The session endpoints of the API.
	/// </summary>
	private readonly ISessionApi api;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminSessionService"/> class.
	/// </summary>
	/// <param name="store">The sessions.</param>
	/// <param name="broker">Gives the access token.</param>
	/// <param name="api">The session endpoints of the API.</param>
	public AdminSessionService(IAdminSessionStore store, IAdminTokenBroker broker, ISessionApi api)
	{
		this.store = store;
		this.broker = broker;
		this.api = api;
	}
	#endregion

	#region IAdminSessionService Implementation
	/// <inheritdoc />
	public async Task EndAsync(string? sessionId, string? visitorAddress, CancellationToken cancellationToken)
	{
		if (string.IsNullOrEmpty(sessionId))
		{
			return;
		}

		try
		{
			var token = await broker.GetAccessTokenAsync(sessionId, visitorAddress, cancellationToken).ConfigureAwait(false);
			if (token.IsSuccess)
			{
				_ = await api.RevokeCurrentAsync(token.Value, visitorAddress, cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			store.Remove(sessionId);
		}
	}
	#endregion
}
