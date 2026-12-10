using ParkingTracker.Domain.Features.RefreshRuns.Errors;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Fetches;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How much one source fetch moved: the upstream requests, the rows parsed and the bytes received, each zero or more.
///              The admin app and the memory measurements of the jobs host read them.
/// </summary>
public sealed record FetchVolume
{
	#region Static Instances
	/// <summary>
	/// The volume of a fetch that sent nothing.
	/// </summary>
	public static readonly FetchVolume None = new(0, 0, 0);
	#endregion

	#region Properties
	/// <summary>
	/// Gets the number of upstream requests, pages included.
	/// </summary>
	public int Requests { get; }

	/// <summary>
	/// Gets the number of rows parsed.
	/// </summary>
	public int Rows { get; }

	/// <summary>
	/// Gets the number of bytes received.
	/// </summary>
	public long Bytes { get; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FetchVolume"/> class.
	/// </summary>
	/// <param name="requests">The number of requests.</param>
	/// <param name="rows">The number of rows.</param>
	/// <param name="bytes">The number of bytes.</param>
	private FetchVolume(int requests, int rows, long bytes)
	{
		Requests = requests;
		Rows = rows;
		Bytes = bytes;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the volume of a fetch.
	/// </summary>
	/// <param name="requests">The number of upstream requests.</param>
	/// <param name="rows">The number of rows parsed.</param>
	/// <param name="bytes">The number of bytes received.</param>
	/// <returns>The volume, or a <see cref="RefreshRunErrors.VolumeInvalid"/> failure when a count is negative.</returns>
	public static Result<FetchVolume> Create(int requests, int rows, long bytes)
	{
		return requests >= 0 && rows >= 0 && bytes >= 0
			? new FetchVolume(requests, rows, bytes)
			: Result.Failure<FetchVolume>(RefreshRunErrors.VolumeInvalid);
	}
	#endregion
}
