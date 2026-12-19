using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Availability.Commands.CleanUpCounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="CleanUpAvailabilityCountsCommand"/> (ADR-0045 section 5): deletes the counter rows whose bucket started more
///              than 24 hours ago, and the daily totals of days more than 30 days back, so a stored count never outlives its retention.
///              It runs whether or not the feature is on, so switching it off lets the counts disappear within the hour.
/// </summary>
public sealed class CleanUpAvailabilityCountsCommandHandler : ICommandHandler<CleanUpAvailabilityCountsCommand, DeletedCounts>
{
	#region Fields
	/// <summary>
	/// Deletes the counters and the totals.
	/// </summary>
	private readonly IAvailabilityCountStore counts;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CleanUpAvailabilityCountsCommandHandler"/> class.
	/// </summary>
	/// <param name="counts">Deletes the counters and the totals.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CleanUpAvailabilityCountsCommandHandler(IAvailabilityCountStore counts, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(counts);
		ArgumentNullException.ThrowIfNull(clock);
		this.counts = counts;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DeletedCounts>> Handle(CleanUpAvailabilityCountsCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var now = clock.GetUtcNow();
		var deleted = await counts.DeleteExpiredAsync(now - AvailabilityThresholds.CountRetention, BrusselsTime.At(now).Date.AddDays(-AvailabilityThresholds.TotalsRetentionDays), cancellationToken).ConfigureAwait(false);
		return deleted;
	}
	#endregion
}
