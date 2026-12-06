namespace ParkingTracker.Application.Features.DataSources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A short memory of which path answered the latest decisions and when a fallback to the upstream services happened. The
///              emulator test reads it; the app also writes the fallback to its log. It holds no position, address or token.
/// </summary>
public interface IDataSourceLog
{
	#region Properties
	/// <summary>
	/// Gets the latest entries, oldest first.
	/// </summary>
	IReadOnlyList<string> Entries { get; }
	#endregion

	#region Methods
	/// <summary>
	/// Adds an entry; the oldest entries are dropped beyond a fixed number.
	/// </summary>
	/// <param name="entry">The entry, for example <c>api</c>, <c>upstream</c> or <c>fallback ParkingApi.Unavailable</c>.</param>
	/// <exception cref="ArgumentException"><paramref name="entry"/> is empty.</exception>
	void Add(string entry);
	#endregion
}
