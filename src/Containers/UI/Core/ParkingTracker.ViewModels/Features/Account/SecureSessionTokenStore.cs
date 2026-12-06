using System.Globalization;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.ViewModels.Features.Account;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The <see cref="ISessionTokenStore"/> over an encrypted key-value storage (ADR-0015): the host passes the Android keystore storage,
///              never the device database. The three values are written refresh token first, so that an interrupted write leaves a refresh
///              token that works rather than a spent one. A read that finds one of the values missing or unreadable reports nobody signed in.
///              Storage operations cannot be interrupted; cancellation is checked before each operation. No token is logged.
///              <see cref="SessionChanged"/> is raised after a save and after a delete, so that the shell of the app shows the sign-in screen
///              or the map without asking the server.
/// </summary>
public sealed class SecureSessionTokenStore : ISessionTokenStore
{
	#region Constants
	/// <summary>
	/// The key of the access token.
	/// </summary>
	public const string AccessTokenKey = "session.accessToken";

	/// <summary>
	/// The key of the moment the access token expires, in the round-trip format.
	/// </summary>
	public const string ExpiryKey = "session.accessTokenExpiresAt";

	/// <summary>
	/// The key of the refresh token.
	/// </summary>
	public const string RefreshTokenKey = "session.refreshToken";
	#endregion

	#region Fields
	/// <summary>
	/// The encrypted storage.
	/// </summary>
	private readonly IKeyValueStorage storage;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SecureSessionTokenStore"/> class.
	/// </summary>
	/// <param name="storage">The encrypted storage.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="storage"/> is <see langword="null"/>.</exception>
	public SecureSessionTokenStore(IKeyValueStorage storage)
	{
		ArgumentNullException.ThrowIfNull(storage);
		this.storage = storage;
	}
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? SessionChanged;
	#endregion

	#region ISessionTokenStore Implementation
	/// <inheritdoc />
	public async Task<SessionTokens?> GetAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var access = await storage.ReadAsync(AccessTokenKey).ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();
		var expiry = await storage.ReadAsync(ExpiryKey).ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();
		var refresh = await storage.ReadAsync(RefreshTokenKey).ConfigureAwait(false);
		if (string.IsNullOrEmpty(access) || string.IsNullOrEmpty(refresh)
			|| !DateTimeOffset.TryParse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt))
		{
			return null;
		}

		return new SessionTokens(access, expiresAt, refresh);
	}

	/// <inheritdoc />
	public async Task SaveAsync(SessionTokens tokens, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(tokens);
		cancellationToken.ThrowIfCancellationRequested();
		await storage.WriteAsync(RefreshTokenKey, tokens.RefreshToken).ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();
		await storage.WriteAsync(ExpiryKey, tokens.AccessTokenExpiresAt.ToString("O", CultureInfo.InvariantCulture)).ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();
		await storage.WriteAsync(AccessTokenKey, tokens.AccessToken).ConfigureAwait(false);
		RaiseSessionChanged();
	}

	/// <inheritdoc />
	public async Task ClearAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		await storage.DeleteAsync(AccessTokenKey).ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();
		await storage.DeleteAsync(ExpiryKey).ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();
		await storage.DeleteAsync(RefreshTokenKey).ConfigureAwait(false);
		RaiseSessionChanged();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Raises <see cref="SessionChanged"/> once the storage holds the new state. A handler that throws is skipped, so that a screen
	/// that fails to draw can neither undo a sign-in nor keep a sign-out from completing.
	/// </summary>
	private void RaiseSessionChanged()
	{
		var handlers = SessionChanged;
		if (handlers is null)
		{
			return;
		}

		foreach (var handler in handlers.GetInvocationList().Cast<EventHandler>())
		{
#pragma warning disable CA1031 // The tokens are already saved or deleted; a failing subscriber must not turn that into a failure.
			try
			{
				handler(this, EventArgs.Empty);
			}
			catch (Exception)
			{
				// Nothing to do: the subscriber owns its own error handling.
			}
#pragma warning restore CA1031
		}
	}
	#endregion
}
