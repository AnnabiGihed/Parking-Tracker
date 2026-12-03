using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.CleanUpExpiredData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="CleanUpExpiredDataCommand"/>: turns the retention of each kind of data into cutoffs on the clock
///              and lets the cleaner delete what is older. It never touches an account table.
/// </summary>
public sealed class CleanUpExpiredDataCommandHandler : ICommandHandler<CleanUpExpiredDataCommand, CleanupCounts>
{
	#region Constants
	/// <summary>
	/// The days a superseded snapshot is kept after its replacement was fetched.
	/// </summary>
	public const int SupersededRetentionDays = 7;

	/// <summary>
	/// The days a rejected snapshot is kept.
	/// </summary>
	public const int RejectedRetentionDays = 30;

	/// <summary>
	/// The days a staged or validated snapshot, left by a run that stopped, is kept.
	/// </summary>
	public const int StagedRetentionDays = 1;

	/// <summary>
	/// The days a refresh run is kept.
	/// </summary>
	public const int RunRetentionDays = 400;
	#endregion

	#region Fields
	/// <summary>
	/// Deletes the expired data.
	/// </summary>
	private readonly IExpiredDataCleaner cleaner;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CleanUpExpiredDataCommandHandler"/> class.
	/// </summary>
	/// <param name="cleaner">Deletes the expired data.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CleanUpExpiredDataCommandHandler(IExpiredDataCleaner cleaner, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(cleaner);
		ArgumentNullException.ThrowIfNull(clock);
		this.cleaner = cleaner;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<CleanupCounts>> Handle(CleanUpExpiredDataCommand request, CancellationToken cancellationToken)
	{
		var now = clock.GetUtcNow().UtcDateTime;
		var cutoffs = new CleanupCutoffs(
			now.AddDays(-SupersededRetentionDays),
			now.AddDays(-RejectedRetentionDays),
			now.AddDays(-StagedRetentionDays),
			now.AddDays(-RunRetentionDays));
		return await cleaner.DeleteExpiredAsync(cutoffs, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
