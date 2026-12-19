using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Availability.Queries.GetAvailabilityTotals;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetAvailabilityTotalsQuery"/>: reads the daily totals of the last days, today included.
/// </summary>
public sealed class GetAvailabilityTotalsQueryHandler : IQueryHandler<GetAvailabilityTotalsQuery, IReadOnlyList<DailyTotal>>
{
	#region Fields
	/// <summary>
	/// Reads the daily totals.
	/// </summary>
	private readonly IAvailabilityCountStore counts;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetAvailabilityTotalsQueryHandler"/> class.
	/// </summary>
	/// <param name="counts">Reads the daily totals.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetAvailabilityTotalsQueryHandler(IAvailabilityCountStore counts, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(counts);
		ArgumentNullException.ThrowIfNull(clock);
		this.counts = counts;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<IReadOnlyList<DailyTotal>>> Handle(GetAvailabilityTotalsQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var since = BrusselsTime.At(clock.GetUtcNow()).Date.AddDays(1 - request.Days);
		return Result.Success(await counts.ReadDailyTotalsAsync(since, cancellationToken).ConfigureAwait(false));
	}
	#endregion
}
