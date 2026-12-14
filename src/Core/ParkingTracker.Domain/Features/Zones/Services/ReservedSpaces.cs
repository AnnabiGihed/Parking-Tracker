namespace ParkingTracker.Domain.Features.Zones.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The reservation types of on-street parking spaces (parking.brussels <c>typres</c>): which are known and which are limited in time. The names for the user come from the Application layer by type.
/// </summary>
public static class ReservedSpaces
{
	#region Static Instances
	/// <summary>
	/// The reservation types that have a name in the text files of the Application layer.
	/// </summary>
	public static readonly IReadOnlySet<int> KnownTypes = new HashSet<int>([1, 2, 3, 5, 6, 8, 9, 10, 11, 12, 13, 14, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26]);

	/// <summary>
	/// The reservation types that are limited in time.
	/// </summary>
	private static readonly HashSet<int> TimeLimitedTypes = [16, 17, 18];
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether a reservation type has a name for the user.
	/// </summary>
	/// <param name="reservationType">The <c>typres</c> value; 0 is an ordinary space.</param>
	/// <returns><see langword="true"/> when the type is one of <see cref="KnownTypes"/>.</returns>
	public static bool IsKnown(int reservationType) => KnownTypes.Contains(reservationType);

	/// <summary>
	/// Tells whether a reservation type is a time-limited zone (30 minutes, 60 minutes, shop and go), for which a residents' card does not extend the time.
	/// </summary>
	/// <param name="reservationType">The <c>typres</c> value.</param>
	/// <returns><see langword="true"/> for the time-limited types.</returns>
	public static bool IsTimeLimited(int reservationType) => TimeLimitedTypes.Contains(reservationType);
	#endregion
}
