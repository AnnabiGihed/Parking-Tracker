using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Commands.DeleteExpired;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="DeleteExpiredOccupiedSpacesCommand"/> (ADR-0054). It runs whether or not the feature is on, so switching the
///              feature off lets the stored spaces disappear.
/// </summary>
public sealed class DeleteExpiredOccupiedSpacesCommandHandler : ICommandHandler<DeleteExpiredOccupiedSpacesCommand, int>
{
	#region Fields
	/// <summary>
	/// The occupied spaces.
	/// </summary>
	private readonly IOccupiedSpaceStore spaces;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="DeleteExpiredOccupiedSpacesCommandHandler"/> class.
	/// </summary>
	/// <param name="spaces">The occupied spaces.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public DeleteExpiredOccupiedSpacesCommandHandler(IOccupiedSpaceStore spaces, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(clock);
		this.spaces = spaces;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<int>> Handle(DeleteExpiredOccupiedSpacesCommand request, CancellationToken cancellationToken)
	{
		return await spaces.DeleteExpiredAsync(clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
