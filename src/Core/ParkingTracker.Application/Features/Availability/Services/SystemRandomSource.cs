using ParkingTracker.Application.Features.Availability.Abstractions;

namespace ParkingTracker.Application.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IRandomSource"/> of the running app, over the shared random generator of the runtime.
/// </summary>
public sealed class SystemRandomSource : IRandomSource
{
	#region IRandomSource Implementation
	/// <inheritdoc />
	public int Between(int minimum, int maximum) => Random.Shared.Next(minimum, maximum);
	#endregion
}
