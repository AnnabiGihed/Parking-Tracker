using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="CleanUpAccountResourcesCommand"/> (ADR-0043): clears every parking session last written before the
///              cut-off, <see cref="RetentionDays"/> days before today. The row stays as a tombstone with a higher revision. A session
///              written within that time is kept whatever its age, because a timer lasts one day at most, so one that nobody touched for
///              30 days has no running timer. It also deletes the expired codes of shared cars (ADR-0058).
/// </summary>
public sealed class CleanUpAccountResourcesCommandHandler : ICommandHandler<CleanUpAccountResourcesCommand, CleanUpAccountResourcesResponse>
{
	#region Constants
	/// <summary>
	/// The days a parking session that nobody wrote is kept.
	/// </summary>
	public const int RetentionDays = 30;
	#endregion

	#region Fields
	/// <summary>
	/// The set-based maintenance writes.
	/// </summary>
	private readonly IAccountMaintenanceStore maintenance;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CleanUpAccountResourcesCommandHandler"/> class.
	/// </summary>
	/// <param name="maintenance">The set-based maintenance writes.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CleanUpAccountResourcesCommandHandler(IAccountMaintenanceStore maintenance, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(maintenance);
		ArgumentNullException.ThrowIfNull(clock);
		this.maintenance = maintenance;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<CleanUpAccountResourcesResponse>> Handle(CleanUpAccountResourcesCommand request, CancellationToken cancellationToken)
	{
		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		var cutoff = today.AddDays(-RetentionDays);
		var sessions = await maintenance.ClearStaleParkingSessionsAsync(cutoff, today, cancellationToken).ConfigureAwait(false);
		var codes = await maintenance.DeleteExpiredCarShareCodesAsync(clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
		return new CleanUpAccountResourcesResponse(sessions, codes);
	}
	#endregion
}
