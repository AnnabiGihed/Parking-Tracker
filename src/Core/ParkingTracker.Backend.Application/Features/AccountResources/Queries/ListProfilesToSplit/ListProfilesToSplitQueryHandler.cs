using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.AccountResources.Queries.ListProfilesToSplit;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="ListProfilesToSplitQuery"/> (ADR-0043): lists the accounts that still need to be moved, from the plain columns of
///              the profile rows; it decrypts nothing.
/// </summary>
public sealed class ListProfilesToSplitQueryHandler : IQueryHandler<ListProfilesToSplitQuery, IReadOnlyList<Guid>>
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
	/// Initializes a new instance of the <see cref="ListProfilesToSplitQueryHandler"/> class.
	/// </summary>
	/// <param name="maintenance">The set-based maintenance reads.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ListProfilesToSplitQueryHandler(IAccountMaintenanceStore maintenance, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(maintenance);
		ArgumentNullException.ThrowIfNull(clock);
		this.maintenance = maintenance;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<Guid>>> Handle(ListProfilesToSplitQuery request, CancellationToken cancellationToken)
	{
		var accounts = await maintenance.ListProfilesToSplitAsync(DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime), request.Limit, cancellationToken).ConfigureAwait(false);
		return Result.Success<IReadOnlyList<Guid>>([.. accounts.Select(account => account.Value)]);
	}
	#endregion
}
