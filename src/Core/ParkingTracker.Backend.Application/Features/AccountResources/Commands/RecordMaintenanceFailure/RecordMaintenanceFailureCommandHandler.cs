using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Commands.RecordMaintenanceFailure;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="RecordMaintenanceFailureCommand"/> (ADR-0043): stores today as the day the maintenance failed on the
///              profile, with one statement on a plain column, so it works even when the profile cannot be decrypted.
/// </summary>
public sealed class RecordMaintenanceFailureCommandHandler : ICommandHandler<RecordMaintenanceFailureCommand>
{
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
	/// Initializes a new instance of the <see cref="RecordMaintenanceFailureCommandHandler"/> class.
	/// </summary>
	/// <param name="maintenance">The set-based maintenance writes.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RecordMaintenanceFailureCommandHandler(IAccountMaintenanceStore maintenance, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(maintenance);
		ArgumentNullException.ThrowIfNull(clock);
		this.maintenance = maintenance;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(RecordMaintenanceFailureCommand request, CancellationToken cancellationToken)
	{
		await maintenance.RecordMaintenanceFailureAsync(new UserAccountId(request.AccountId), DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false);
		return Result.Success();
	}
	#endregion
}
