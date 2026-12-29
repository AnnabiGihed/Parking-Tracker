using ParkingTracker.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Infrastructure.Tests.Features.Accounts.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : A token store in memory that counts its writes and clears, so that a test can prove when the session was saved, replaced or deleted
///              without a phone.
/// </summary>
internal sealed class InMemorySessionTokenStore : ISessionTokenStore
{
	#region Fields
	/// <summary>
	/// The saved tokens, or <see langword="null"/> when nobody is signed in.
	/// </summary>
	private SessionTokens? current;

	/// <summary>
	/// How many times the tokens were deleted.
	/// </summary>
	private int clears;
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? SessionChanged;
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets a value indicating whether <see cref="ClearAsync"/> fails like a secure storage that cannot be written.
	/// </summary>
	public bool FailClears { get; set; }

	/// <summary>
	/// Gets or sets what happens before the tokens are read, for example the cancel of the request that reads them.
	/// </summary>
	public Action? BeforeRead { get; set; }

	/// <summary>
	/// Gets or sets what happens when a save begins, for example the cancel of the request that saves.
	/// </summary>
	public Action? BeforeSave { get; set; }

	/// <summary>
	/// Gets the saved tokens, or <see langword="null"/> when nobody is signed in.
	/// </summary>
	public SessionTokens? Current => Volatile.Read(ref current);

	/// <summary>
	/// Gets how many times the tokens were deleted.
	/// </summary>
	public int Clears => Volatile.Read(ref clears);
	#endregion

	#region Public Methods
	/// <summary>
	/// Puts tokens in the store as if the user had signed in before.
	/// </summary>
	/// <param name="tokens">The tokens.</param>
	public void Seed(SessionTokens tokens) => Volatile.Write(ref current, tokens);
	#endregion

	#region ISessionTokenStore Implementation
	/// <inheritdoc />
	public Task<SessionTokens?> GetAsync(CancellationToken cancellationToken = default)
	{
		BeforeRead?.Invoke();
		return Task.FromResult(Current);
	}

	/// <inheritdoc />
	public Task SaveAsync(SessionTokens tokens, CancellationToken cancellationToken = default)
	{
		BeforeSave?.Invoke();
		cancellationToken.ThrowIfCancellationRequested();
		Volatile.Write(ref current, tokens);
		SessionChanged?.Invoke(this, EventArgs.Empty);
		return Task.CompletedTask;
	}

	/// <inheritdoc />
	public Task ClearAsync(CancellationToken cancellationToken = default)
	{
		if (FailClears)
		{
			throw new IOException("The secure storage cannot be written.");
		}

		Volatile.Write(ref current, null);
		_ = Interlocked.Increment(ref clears);
		SessionChanged?.Invoke(this, EventArgs.Empty);
		return Task.CompletedTask;
	}
	#endregion
}
