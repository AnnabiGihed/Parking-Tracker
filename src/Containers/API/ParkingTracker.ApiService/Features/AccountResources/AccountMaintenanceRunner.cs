using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ApiService.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One pass of the account maintenance (ADR-0043): clear the forgotten parking sessions and delete the expired
///              codes of shared cars (ADR-0058). One instance at a time runs a pass
///              (an advisory lock in the database). It runs in the API host because only that host holds the rights on the account
///              tables. The log carries counts only.
/// </summary>
public sealed partial class AccountMaintenanceRunner
{
	#region Fields
	/// <summary>
	/// Creates the scope of each unit of work.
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
	/// <param name="scopeFactory">Creates the scope of each unit of work.</param>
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
	/// <param name="deletedShareCodes">The number of expired share codes deleted.</param>
	/// <param name="clearedSessions">The forgotten sessions cleared.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Account maintenance: {ClearedSessions} sessions cleared, {DeletedShareCodes} expired share codes deleted")]
	private partial void LogPass(int clearedSessions, int deletedShareCodes);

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
	/// Runs one pass: the clean-up of the forgotten sessions.
	/// </summary>
	/// <param name="cancellationToken">Cancels the pass.</param>
	/// <returns>A task that completes when the pass ended; a failed clean-up is logged, never thrown.</returns>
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
	/// Runs the clean-up and logs its outcome.
	/// </summary>
	/// <param name="cancellationToken">Cancels the pass.</param>
	/// <returns>A task that completes when the pass ended.</returns>
	private async Task RunPassAsync(CancellationToken cancellationToken)
	{
		var cleanedUp = await CleanUpAsync(cancellationToken).ConfigureAwait(false);
		LogPass(cleanedUp.DeletedSessions, cleanedUp.DeletedShareCodes);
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
