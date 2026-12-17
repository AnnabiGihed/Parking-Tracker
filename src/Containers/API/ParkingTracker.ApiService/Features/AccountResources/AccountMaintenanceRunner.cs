using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.RecordMaintenanceFailure;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.SplitProfile;
using ParkingTracker.Backend.Application.Features.AccountResources.Queries.ListProfilesToSplit;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One pass of the account maintenance (ADR-0043): move the profiles that were not moved yet (split the card and the places,
///              copy the vehicle into <c>account_vehicles</c>, empty the payload; also the ones an old app wrote since), then clear the
///              forgotten parking sessions. One instance at a time runs a pass (an advisory lock in the database), and a profile that
///              fails is recorded for the day so the next list of the day leaves it out and the others get their turn. Every account is
///              moved in a scope of its own, so one that cannot be moved (an unreadable payload) does not stop the others. It runs in
///              the API host because only that host holds the profile key and the rights on the account tables. The log carries counts
///              only.
/// </summary>
public sealed partial class AccountMaintenanceRunner
{
	#region Fields
	/// <summary>
	/// Creates the scope of each account.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<AccountMaintenanceRunner> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountMaintenanceRunner"/> class.
	/// </summary>
	/// <param name="scopeFactory">Creates the scope of each account.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AccountMaintenanceRunner(IServiceScopeFactory scopeFactory, ILogger<AccountMaintenanceRunner> logger)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopeFactory = scopeFactory;
		this.logger = logger;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs the outcome of a pass.
	/// </summary>
	/// <param name="moved">The profiles moved into the account resources.</param>
	/// <param name="moveFailed">The profiles that could not be moved.</param>
	/// <param name="clearedSessions">The forgotten sessions cleared.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Account maintenance: {Moved} profiles moved ({MoveFailed} failed), {ClearedSessions} sessions cleared")]
	private partial void LogPass(int moved, int moveFailed, int clearedSessions);

	/// <summary>
	/// Logs an account whose move failed.
	/// </summary>
	/// <param name="code">The error code.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "An account could not be processed by the maintenance: {Code}")]
	private partial void LogAccountFailed(string code);

	/// <summary>
	/// Logs the list of accounts to move that could not be read.
	/// </summary>
	/// <param name="code">The error code.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The accounts for the maintenance could not be listed: {Code}")]
	private partial void LogListFailed(string code);

	/// <summary>
	/// Logs a pass that was skipped because another instance runs it.
	/// </summary>
	[LoggerMessage(Level = LogLevel.Information, Message = "Account maintenance skipped: another instance runs the pass")]
	private partial void LogPassSkipped();

	/// <summary>
	/// Logs a clean-up that failed.
	/// </summary>
	/// <param name="code">The error code.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "The account clean-up failed: {Code}")]
	private partial void LogCleanUpFailed(string code);
	#endregion

	#region Public Methods
	/// <summary>
	/// Runs one pass: the move of the profiles, then the clean-up.
	/// </summary>
	/// <param name="cancellationToken">Cancels the pass.</param>
	/// <returns>A task that completes when the pass ended; a failure of one account is logged and counted, never thrown.</returns>
	public async Task RunOnceAsync(CancellationToken cancellationToken)
	{
		// The scope of the lock lives as long as the pass: the lock belongs to the open connection of its context.
		var lockScope = scopeFactory.CreateAsyncScope();
		await using (lockScope.ConfigureAwait(false))
		{
			var holder = await lockScope.ServiceProvider.GetRequiredService<IAccountMaintenanceLock>().TryAcquireAsync(cancellationToken).ConfigureAwait(false);
			if (holder is null)
			{
				LogPassSkipped();
				return;
			}

			await using (holder.ConfigureAwait(false))
			{
				await RunPassAsync(cancellationToken).ConfigureAwait(false);
			}
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs the move of the profiles and the clean-up.
	/// </summary>
	/// <param name="cancellationToken">Cancels the pass.</param>
	/// <returns>A task that completes when the pass ended.</returns>
	private async Task RunPassAsync(CancellationToken cancellationToken)
	{
		var moved = await ForEachAccountAsync(new ListProfilesToSplitQuery(AccountMaintenanceOptions.MaximumProfilesPerPass), id => new SplitProfileCommand(id), cancellationToken).ConfigureAwait(false);
		var cleanedUp = await CleanUpAsync(cancellationToken).ConfigureAwait(false);
		LogPass(moved.Done, moved.Failed, cleanedUp.DeletedSessions);
	}

	/// <summary>
	/// Lists the accounts a query names and sends one command per account, each in its own scope.
	/// </summary>
	/// <param name="list">The query that lists the accounts.</param>
	/// <param name="commandFor">Builds the command of an account.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>The number of accounts that succeeded and the number that failed.</returns>
	private async Task<(int Done, int Failed)> ForEachAccountAsync(IQuery<IReadOnlyList<Guid>> list, Func<Guid, ICommand<bool>> commandFor, CancellationToken cancellationToken)
	{
		IReadOnlyList<Guid> accounts;
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var sender = scope.ServiceProvider.GetRequiredService<ISender>();
			var listed = await sender.Send(list, cancellationToken).ConfigureAwait(false);
			if (listed.IsFailure)
			{
				LogListFailed(listed.Error.Code);
				return (0, 0);
			}

			accounts = listed.Value;
		}

		var done = 0;
		var failed = 0;
		foreach (var accountId in accounts)
		{
			if (await SendForAccountAsync(commandFor(accountId), cancellationToken).ConfigureAwait(false))
			{
				done++;
			}
			else
			{
				failed++;
				await RecordFailureAsync(accountId, cancellationToken).ConfigureAwait(false);
			}
		}

		return (done, failed);
	}

	/// <summary>
	/// Sends the command of one account in a scope of its own.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns><see langword="true"/> when the command succeeded.</returns>
	private async Task<bool> SendForAccountAsync(ICommand<bool> command, CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var sender = scope.ServiceProvider.GetRequiredService<ISender>();
			var result = await sender.Send(command, cancellationToken).ConfigureAwait(false);
			if (result.IsFailure)
			{
				// The error code only: the account identifier stays out of the log, and the next pass tries again.
				LogAccountFailed(result.Error.Code);
			}

			return result.IsSuccess;
		}
	}

	/// <summary>
	/// Records that the maintenance failed on an account today, so the lists of the day leave it out.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task that completes when the day is recorded.</returns>
	private async Task RecordFailureAsync(Guid accountId, CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var sender = scope.ServiceProvider.GetRequiredService<ISender>();
			var result = await sender.Send(new RecordMaintenanceFailureCommand(accountId), cancellationToken).ConfigureAwait(false);
			if (result.IsFailure)
			{
				LogAccountFailed(result.Error.Code);
			}
		}
	}

	/// <summary>
	/// Runs the clean-up of the forgotten sessions.
	/// </summary>
	/// <param name="cancellationToken">Cancels the clean-up.</param>
	/// <returns>What the clean-up removed; zeros when it failed.</returns>
	private async Task<CleanUpAccountResourcesResponse> CleanUpAsync(CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var sender = scope.ServiceProvider.GetRequiredService<ISender>();
			var result = await sender.Send(new CleanUpAccountResourcesCommand(), cancellationToken).ConfigureAwait(false);
			if (result.IsFailure)
			{
				LogCleanUpFailed(result.Error.Code);
				return new CleanUpAccountResourcesResponse(0);
			}

			return result.Value;
		}
	}
	#endregion
}
