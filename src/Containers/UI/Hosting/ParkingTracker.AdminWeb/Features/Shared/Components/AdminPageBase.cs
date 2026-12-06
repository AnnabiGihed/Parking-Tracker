using Microsoft.AspNetCore.Components;
using ParkingTracker.AdminWeb.Features.AdminApi;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.AdminWeb.Features.Shared.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The base of the admin pages: it injects the API client and the clock, owns the token that cancels a page's calls when the
///              page is left, and runs a call so that a failure becomes an error message for the page instead of an exception. A page
///              shows <see cref="ErrorMessage"/> in an error notice and keeps what it already had on screen.
/// </summary>
public abstract class AdminPageBase : ComponentBase, IDisposable
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the admin API client.
	/// </summary>
	[Inject]
	protected IAdminApiClient Api { get; set; } = default!;

	/// <summary>
	/// Gets or sets the clock.
	/// </summary>
	[Inject]
	protected TimeProvider Clock { get; set; } = default!;
	#endregion

	#region Fields
	/// <summary>
	/// Cancels the calls of the page when it is disposed.
	/// </summary>
	private readonly CancellationTokenSource lifetime = new();
	#endregion

	#region Properties
	/// <summary>
	/// Gets the token that is cancelled when the page is disposed.
	/// </summary>
	protected CancellationToken Cancellation => lifetime.Token;

	/// <summary>
	/// Gets a value indicating whether a load is running.
	/// </summary>
	protected bool IsLoading { get; private set; }

	/// <summary>
	/// Gets or sets the message of the last failure, or <see langword="null"/> when the last call worked.
	/// </summary>
	protected string? ErrorMessage { get; set; }
	#endregion

	#region Protected Methods
	/// <summary>
	/// Runs a call that returns a value, keeping its failure as <see cref="ErrorMessage"/>.
	/// </summary>
	/// <typeparam name="T">The contract record of the answer.</typeparam>
	/// <param name="call">The call; it receives the token of the page.</param>
	/// <returns>The value, or <see langword="null"/> after a failure or when the page was left.</returns>
	protected async Task<T?> LoadAsync<T>(Func<CancellationToken, Task<Result<T>>> call)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(call);
		IsLoading = true;
		ErrorMessage = null;
		try
		{
			var result = await call(Cancellation).ConfigureAwait(true);
			if (result.IsFailure)
			{
				ErrorMessage = result.Error.Message;
				return null;
			}

			return result.Value;
		}
		catch (OperationCanceledException) when (Cancellation.IsCancellationRequested)
		{
			return null;
		}
		finally
		{
			IsLoading = false;
		}
	}

	/// <summary>
	/// Runs a call that returns no value, keeping its failure as <see cref="ErrorMessage"/>.
	/// </summary>
	/// <param name="call">The call; it receives the token of the page.</param>
	/// <returns><see langword="true"/> when the call worked.</returns>
	protected async Task<bool> RunAsync(Func<CancellationToken, Task<Result>> call)
	{
		ArgumentNullException.ThrowIfNull(call);
		ErrorMessage = null;
		try
		{
			var result = await call(Cancellation).ConfigureAwait(true);
			if (result.IsFailure)
			{
				ErrorMessage = result.Error.Message;
			}

			return result.IsSuccess;
		}
		catch (OperationCanceledException) when (Cancellation.IsCancellationRequested)
		{
			return false;
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Cancels the calls of the page and releases its token source.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (!disposing)
		{
			return;
		}

		lifetime.Cancel();
		lifetime.Dispose();
	}
	#endregion
}
