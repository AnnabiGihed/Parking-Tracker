namespace ParkingTracker.Application.Features.Availability.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The source of the random delay before an event is sent, injected so that a test fixes the delay.
/// </summary>
public interface IRandomSource
{
	#region Methods
	/// <summary>
	/// Picks a whole number.
	/// </summary>
	/// <param name="minimum">The smallest number, inclusive.</param>
	/// <param name="maximum">The largest number, exclusive.</param>
	/// <returns>A number from <paramref name="minimum"/> up to but not including <paramref name="maximum"/>.</returns>
	int Between(int minimum, int maximum);
	#endregion
}
