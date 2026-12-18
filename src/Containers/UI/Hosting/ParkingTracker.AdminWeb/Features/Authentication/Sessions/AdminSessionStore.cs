using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using ParkingTracker.AdminWeb.Features.Authentication.Tokens;
using ParkingTracker.Contracts.Features.Sessions;

namespace ParkingTracker.AdminWeb.Features.Authentication.Sessions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The in-memory <see cref="IAdminSessionStore"/>. A session id is 32 random bytes; a session ends 8 hours after sign-in
///              whatever the activity (the cookie's own sliding hour is a second, shorter limit). Ended sessions are dropped when the
///              store is next used, so the store stays as small as the number of admins signed in.
/// </summary>
public sealed class AdminSessionStore : IAdminSessionStore
{
	#region Constants
	/// <summary>
	/// The number of random bytes of a session id.
	/// </summary>
	private const int SessionIdBytes = 32;
	#endregion

	#region Static Instances
	/// <summary>
	/// How long a session lives after sign-in.
	/// </summary>
	public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(8);
	#endregion

	#region Fields
	/// <summary>
	/// The sessions by id.
	/// </summary>
	private readonly ConcurrentDictionary<string, AdminSession> sessions = new(StringComparer.Ordinal);

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminSessionStore"/> class.
	/// </summary>
	/// <param name="clock">The clock.</param>
	public AdminSessionStore(TimeProvider clock)
	{
		this.clock = clock;
	}
	#endregion

	#region IAdminSessionStore Implementation
	/// <inheritdoc />
	public string Create(SessionResponse tokens)
	{
		ArgumentNullException.ThrowIfNull(tokens);
		DropEnded();
		var sessionId = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(SessionIdBytes));
		var session = new AdminSession(new AdminTokens(tokens.AccessToken, tokens.AccessTokenExpiresAt, tokens.RefreshToken), clock.GetUtcNow().Add(SessionLifetime));
		sessions[sessionId] = session;
		return sessionId;
	}

	/// <inheritdoc />
	public bool TryGet(string? sessionId, [NotNullWhen(true)] out AdminSession? session)
	{
		session = null;
		if (string.IsNullOrEmpty(sessionId) || !sessions.TryGetValue(sessionId, out var found))
		{
			return false;
		}

		if (found.ExpiresAt <= clock.GetUtcNow())
		{
			_ = sessions.TryRemove(sessionId, out _);
			return false;
		}

		session = found;
		return true;
	}

	/// <inheritdoc />
	public void Remove(string? sessionId)
	{
		if (!string.IsNullOrEmpty(sessionId))
		{
			_ = sessions.TryRemove(sessionId, out _);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Drops the sessions that reached their end.
	/// </summary>
	private void DropEnded()
	{
		var now = clock.GetUtcNow();
		foreach (var entry in sessions.Where(entry => entry.Value.ExpiresAt <= now))
		{
			_ = sessions.TryRemove(entry.Key, out _);
		}
	}
	#endregion
}
