using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Domain.Features.Cars.ValueObjects;

namespace ParkingTracker.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides about the parked car: with the card of this account, or, for the second person of a shared car, by asking the server
///              (ADR-0058). A free spot check on the map does not use it.
/// </summary>
public interface ICarDecider
{
	#region Methods
	/// <summary>
	/// Reads the side of the shared car, asking the server when the known one is not fresh.
	/// </summary>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>A task with the side; <see cref="CarShareRole.None"/> when sharing does not matter, and <see langword="null"/> when it does and the
	/// side was never read.</returns>
	Task<CarShareRole?> ReadRoleAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Decides whether the parked car may stand where it is.
	/// </summary>
	/// <param name="car">The car.</param>
	/// <param name="accuracyMetres">The accuracy of its position, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">Cancels the decision.</param>
	/// <returns>A task with the decision.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="car"/> is <see langword="null"/>.</exception>
	Task<CarDecision> DecideAsync(ParkedCar car, double? accuracyMetres, CancellationToken cancellationToken = default);
	#endregion
}
