using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.RecordMaintenanceFailure;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.ReduceProfile;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.SplitProfile;
using ParkingTracker.Backend.Application.Features.AccountResources.Queries.ListProfilesToReduce;
using ParkingTracker.Backend.Application.Features.AccountResources.Queries.ListProfilesToSplit;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One pass of the account maintenance (ADR-0043): split the profiles that were not split yet (or were written by an
///              old app  since), reduce the kept payload of the profiles split more than 30 days ago to the vehicle (which has no
///              resource yet and  is never dropped), then clear the forgotten parking sessions. One instance at a time runs a pass
///              (an advisory lock in the database), and a  profile that fails is recorded for the day so the next list of the day
///              leaves it out and the others get their turn. Every account is split in a scope of its own, so  one that cannot be
///              split (an unreadable payload) does not stop the others. It runs in the API host because only that host  holds the
///              profile key and the rights on the account tables. The log carries counts only.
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
	/// <param name="split">The profiles split.</param>
	/// <param name="splitFailed">The profiles that could not be split.</param>
	/// <param name="reduced">The kept payloads reduced to the vehicle.</param>
	/// <param name="reduceFailed">The kept payloads that could not be reduced.</param>
	/// <param name="clearedSessions">The forgotten sessions cleared.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Account maintenance: {Split} profiles split ({SplitFailed} failed), {Reduced} payloads reduced ({ReduceFailed} failed), {ClearedSessions} sessions cleared")]
	private partial void LogPass(int split, int splitFailed, int reduced, int reduceFailed, int clearedSessions);

	/// <summary>
	/// Logs an account whose split or reduction failed.
	/// </summary>
	/// <param name="code">The error code.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "An account could not be processed by the maintenance: {Code}")]
	private partial void LogAccountFailed(string code);

	/// <summary>
	/// Logs a list of accounts, to split or to reduce, that could not be read.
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
	/// Runs one pass: the split of the profiles, then the clean-up.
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
	/// Runs the split, the reduction and the clean-up.
	/// </summary>
	/// <param name="cancellationToken">Cancels the pass.</param>
	/// <returns>A task that completes when the pass ended.</returns>
	private async Task RunPassAsync(CancellationToken cancellationToken)
	{
		var split = await ForEachAccountAsync(new ListProfilesToSplitQuery(AccountMaintenanceOptions.MaximumProfilesPerPass), id => new SplitProfileCommand(id), cancellationToken).ConfigureAwait(false);
		var reduced = await ForEachAccountAsync(new ListProfilesToReduceQuery(AccountMaintenanceOptions.MaximumProfilesPerPass), id => new ReduceProfileCommand(id), cancellationToken).ConfigureAwait(false);
		var cleanedUp = await CleanUpAsync(cancellationToken).ConfigureAwait(false);
		LogPass(split.Done, split.Failed, reduced.Done, reduced.Failed, cleanedUp.DeletedSessions);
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
	/// Runs the clean-up of the kept payloads and the forgotten sessions.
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
