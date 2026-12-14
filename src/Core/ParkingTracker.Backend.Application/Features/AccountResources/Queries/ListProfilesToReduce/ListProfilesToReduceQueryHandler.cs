using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.CleanUpAccountResources;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.ListProfilesToReduce;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ListProfilesToReduceQuery"/> (ADR-0043): lists the accounts whose profile was split before the cut-off,
///              <see cref="CleanUpAccountResourcesCommandHandler.RetentionDays"/> days before today, from the plain columns of the profile
///              rows; it decrypts nothing.
/// </summary>
public sealed class ListProfilesToReduceQueryHandler : IQueryHandler<ListProfilesToReduceQuery, IReadOnlyList<Guid>>
{
	#region Fields
	/// <summary>
	/// The set-based maintenance reads.
	/// </summary>
	private readonly IAccountMaintenanceStore maintenance;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ListProfilesToReduceQueryHandler"/> class.
	/// </summary>
	/// <param name="maintenance">The set-based maintenance reads.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ListProfilesToReduceQueryHandler(IAccountMaintenanceStore maintenance, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(maintenance);
		ArgumentNullException.ThrowIfNull(clock);
		this.maintenance = maintenance;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<Guid>>> Handle(ListProfilesToReduceQuery request, CancellationToken cancellationToken)
	{
		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		var accounts = await maintenance.ListProfilesToReduceAsync(today.AddDays(-CleanUpAccountResourcesCommandHandler.RetentionDays), today, request.Limit, cancellationToken).ConfigureAwait(false);
		return Result.Success<IReadOnlyList<Guid>>([.. accounts.Select(account => account.Value)]);
	}
	#endregion
}
