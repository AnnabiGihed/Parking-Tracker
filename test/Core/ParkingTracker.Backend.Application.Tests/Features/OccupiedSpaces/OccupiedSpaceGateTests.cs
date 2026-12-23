using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;

namespace ParkingTracker.Backend.Application.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="OccupiedSpaceGate"/> (ADR-0054): the writes of one account run one after the other, and leaving
///              twice frees the place once.
/// </summary>
public sealed class OccupiedSpaceGateTests
{
	#region Tests
	/// <summary>
	/// Verifies that a second write of the same account waits until the first one leaves.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EnterAsync_SameAccountTwice_ShouldWaitForTheFirst()
	{
		using var gate = new OccupiedSpaceGate();
		var account = Guid.NewGuid();
		var first = await gate.EnterAsync(account, CancellationToken.None);

		var second = gate.EnterAsync(account, CancellationToken.None);
		second.IsCompleted.Should().BeFalse();
		first.Dispose();
		first.Dispose();

		using var entered = await second;
		gate.EnterAsync(account, CancellationToken.None).IsCompleted.Should().BeFalse("leaving twice must not let two in");
	}

	/// <summary>
	/// Verifies that a caller that gives up while it waits does not keep the place.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task EnterAsync_CancelledWhileWaiting_ShouldNotHoldThePlace()
	{
		using var gate = new OccupiedSpaceGate();
		using var cancellation = new CancellationTokenSource();
		var account = Guid.NewGuid();
		var first = await gate.EnterAsync(account, CancellationToken.None);
		var waiting = gate.EnterAsync(account, cancellation.Token);

		await cancellation.CancelAsync();
		var wait = () => waiting;
		_ = await wait.Should().ThrowAsync<OperationCanceledException>();
		first.Dispose();

		using var next = await gate.EnterAsync(account, CancellationToken.None);
		next.Should().NotBeNull();
	}
	#endregion
}
