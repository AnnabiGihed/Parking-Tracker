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
	/// Gets a value indicating whether the server said a short time ago whether it offers sharing. An app that keeps running for days must
	/// ask again, or it would miss that sharing was switched on and take another person's car for its own.
	/// </summary>
	bool IsOfferFresh { get; }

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
	/// Learns the side before a write that was made without knowing it: loads the client configuration when it was never loaded, then
	/// reads the status.
	/// </summary>
	/// <param name="cancellationToken">Cancels the requests.</param>
	/// <returns>A task with the outcome. On success, <see cref="Current"/> is <see langword="null"/> only when sharing does not matter.</returns>
	Task<Result> LearnAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the status after the server refused a change of the car, also when this phone believes that sharing is not offered: it may
	/// have been switched on again since the phone last asked.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the outcome.</returns>
	Task<Result> ConfirmAsync(CancellationToken cancellationToken = default);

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

	/// <summary>
	/// Says whether a lost change was reported that no screen has taken yet, and marks it as taken.
	/// </summary>
	/// <returns>Whether there was one.</returns>
	bool TakeDroppedChange();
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
