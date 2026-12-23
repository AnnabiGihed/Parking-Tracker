using ParkingTracker.Domain.Features.OccupiedSpaces.Services;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Counts how often an account took another space in the last hour (ADR-0054), so that one account cannot paint a street red by
///              saving its car on one space after another. It holds moments only, never a position, lives in the memory of the process, and
///              forgets an account an hour after its last change.
/// </summary>
public sealed class OccupiedSpaceChangeLimit
{
	#region Static Instances
	/// <summary>
	/// The time in which the changes are counted.
	/// </summary>
	private static readonly TimeSpan Window = TimeSpan.FromHours(1);
	#endregion

	#region Fields
	/// <summary>
	/// Guards the changes.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The moments of the last changes of each account, oldest first.
	/// </summary>
	private readonly Dictionary<Guid, Queue<DateTimeOffset>> changes = [];
	#endregion

	#region Public Methods
	/// <summary>
	/// Records a change when the account has one left.
	/// </summary>
	/// <param name="accountId">The identifier of the account.</param>
	/// <param name="now">The current moment.</param>
	/// <returns><see langword="true"/> when the account may take the space, <see langword="false"/> above <see cref="OccupiedSpaceRules.MaximumChangesPerHour"/>.</returns>
	public bool TryRecord(Guid accountId, DateTimeOffset now)
	{
		lock (gate)
		{
			Forget(now);
			if (!changes.TryGetValue(accountId, out var moments))
			{
				moments = new Queue<DateTimeOffset>();
				changes.Add(accountId, moments);
			}

			if (moments.Count >= OccupiedSpaceRules.MaximumChangesPerHour)
			{
				return false;
			}

			moments.Enqueue(now);
			return true;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Removes the changes that left the window, and the accounts that have none left.
	/// </summary>
	/// <param name="now">The current moment.</param>
	private void Forget(DateTimeOffset now)
	{
		foreach (var (accountId, moments) in changes.ToList())
		{
			while (moments.TryPeek(out var oldest) && oldest + Window <= now)
			{
				_ = moments.Dequeue();
			}

			if (moments.Count == 0)
			{
				_ = changes.Remove(accountId);
			}
		}
	}
	#endregion
}
