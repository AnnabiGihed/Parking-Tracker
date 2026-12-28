using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.CarSharing.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The side of the shared car this account is on, in memory only (ADR-0058), so that everything that works on the parked car
///              knows whose car it is.
/// </summary>
public interface ICarShareStore
{
	#region Properties
	/// <summary>
	/// Gets the last status the server gave, or <see langword="null"/> when none is known.
	/// </summary>
	CarShareStatus? Current { get; }

	/// <summary>
	/// Gets a value indicating whether sharing matters: the server offers it, or a share is known. Otherwise nothing is asked.
	/// </summary>
	bool IsSharingPossible { get; }

	/// <summary>
	/// Gets a value indicating whether two accounts use the car.
	/// </summary>
	bool IsShared { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Reads the status from the server when sharing matters and the known one is not fresh.
	/// </summary>
	/// <param name="force">Whether to read even a fresh status.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the outcome.</returns>
	Task<Result> RefreshAsync(bool force = false, CancellationToken cancellationToken = default);

	/// <summary>
	/// Takes over a status the server just gave.
	/// </summary>
	/// <param name="status">The status.</param>
	/// <exception cref="ArgumentNullException"><paramref name="status"/> is <see langword="null"/>.</exception>
	void Apply(CarShareStatus status);

	/// <summary>
	/// Tells that a change of the parked car or its timer was lost because the account got another car.
	/// </summary>
	void ReportDroppedChange();
	#endregion

	#region Events
	/// <summary>
	/// Raised when anything shown about sharing may have changed.
	/// </summary>
	event EventHandler? Changed;

	/// <summary>
	/// Raised first when the account gets another car: it joins one, or stops using one, or uses another share. Raised to drop what is held
	/// of the former car. A second person joining the account's own car is no such change.
	/// </summary>
	event EventHandler? RoleChanging;

	/// <summary>
	/// Raised after <see cref="RoleChanging"/>, to load what belongs to the car of now.
	/// </summary>
	event EventHandler? RoleChanged;

	/// <summary>
	/// Raised when a change was lost, see <see cref="ReportDroppedChange"/>.
	/// </summary>
	event EventHandler? ChangeDropped;
	#endregion
}
