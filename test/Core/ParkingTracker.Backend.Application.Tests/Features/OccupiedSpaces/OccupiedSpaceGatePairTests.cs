using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;

namespace ParkingTracker.Backend.Application.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the entry of two accounts at once, which a join of a shared car takes (ADR-0058): it must never
///              deadlock, neither on one shared lock nor against the opposite order, and a cancelled wait keeps nothing.
/// </summary>
public sealed class OccupiedSpaceGatePairTests : IDisposable
{
	#region Static Instances
	/// <summary>
	/// The longest a wait may take before the test counts it as a deadlock.
	/// </summary>
	private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);
	#endregion

	#region Fields
	/// <summary>
	/// The gate under test.
	/// </summary>
	private readonly OccupiedSpaceGate gate = new();
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		gate.Dispose();
	}
	#endregion

	#region Pair Tests
	/// <summary>
	/// Verifies that two accounts that share a lock take it once, and free it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EnterAsync_TwoAccountsOfOneLock_ShouldNotDeadlock()
	{
		var first = AccountOfLock(5);
		var second = AccountOfLock(5);

		var pair = await gate.EnterAsync(first, second, CancellationToken.None).WaitAsync(Limit);
		var waiting = gate.EnterAsync(second, CancellationToken.None);
		waiting.IsCompleted.Should().BeFalse();
		pair.Dispose();

		using var again = await waiting.WaitAsync(Limit);
	}

	/// <summary>
	/// Verifies that two pairs that name the same accounts in opposite order both get through, one after the other.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EnterAsync_TwoPairsInOppositeOrder_ShouldNotDeadlock()
	{
		var low = AccountOfLock(3);
		var high = AccountOfLock(40);
		var held = await gate.EnterAsync(high, CancellationToken.None);
		var forward = EnterAndLeaveAsync(low, high);
		var backward = EnterAndLeaveAsync(high, low);
		held.Dispose();

		var both = Task.WhenAll(forward, backward);
		await both.WaitAsync(Limit);
		both.IsCompletedSuccessfully.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a wait cancelled at the second lock frees the first one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EnterAsync_CancelledAtTheSecondLock_ShouldFreeTheFirst()
	{
		var low = AccountOfLock(3);
		var high = AccountOfLock(40);
		using var held = await gate.EnterAsync(high, CancellationToken.None);
		using var cancellation = new CancellationTokenSource();
		var pair = gate.EnterAsync(high, low, cancellation.Token);
		pair.IsCompleted.Should().BeFalse();

		await cancellation.CancelAsync();

		await pair.Invoking(task => task).Should().ThrowAsync<OperationCanceledException>();
		using var free = await gate.EnterAsync(low, CancellationToken.None).WaitAsync(Limit);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes an account that the gate puts on a given one of its 64 locks.
	/// </summary>
	/// <param name="index">The lock.</param>
	/// <returns>The account.</returns>
	private static Guid AccountOfLock(int index)
	{
		var id = Guid.NewGuid();
		while ((id.GetHashCode() & int.MaxValue) % 64 != index)
		{
			id = Guid.NewGuid();
		}

		return id;
	}

	/// <summary>
	/// Enters for two accounts and leaves at once.
	/// </summary>
	/// <param name="first">One account.</param>
	/// <param name="second">The other account.</param>
	/// <returns>A task that completes when both locks were held and freed.</returns>
	private async Task EnterAndLeaveAsync(Guid first, Guid second)
	{
		using var entry = await gate.EnterAsync(first, second, CancellationToken.None).ConfigureAwait(false);
	}
	#endregion
}
