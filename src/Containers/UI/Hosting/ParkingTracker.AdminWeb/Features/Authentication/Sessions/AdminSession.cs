using ParkingTracker.AdminWeb.Features.Authentication.Tokens;

namespace ParkingTracker.AdminWeb.Features.Authentication.Sessions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One admin session in the server-side store: the current tokens, the moment the session ends whatever the activity (8
///              hours after sign-in) and the lock that serializes the refresh. A refresh token is single use and a reused one revokes
///              the whole family at the API, so two calls must never refresh at once; the lock is per session, so sessions do not wait
///              for one another.
/// </summary>
public sealed class AdminSession
{
	#region Fields
	/// <summary>
	/// The current tokens; replaced as a whole.
	/// </summary>
	private volatile AdminTokens tokens;
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the current tokens. Write it only while holding <see cref="RefreshGate"/>.
	/// </summary>
	public AdminTokens Tokens
	{
		get => tokens;
		set => tokens = value;
	}

	/// <summary>
	/// Gets the moment the session ends, whatever the activity.
	/// </summary>
	public DateTimeOffset ExpiresAt { get; }

	/// <summary>
	/// Gets the lock that serializes the refresh of this session.
	/// </summary>
	public SemaphoreSlim RefreshGate { get; } = new(1, 1);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminSession"/> class.
	/// </summary>
	/// <param name="tokens">The tokens of the sign-in.</param>
	/// <param name="expiresAt">When the session ends.</param>
	public AdminSession(AdminTokens tokens, DateTimeOffset expiresAt)
	{
		ArgumentNullException.ThrowIfNull(tokens);
		this.tokens = tokens;
		ExpiresAt = expiresAt;
	}
	#endregion
}
