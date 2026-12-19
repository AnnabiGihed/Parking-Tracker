using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Backend.Application.Features.Availability.Services;

namespace ParkingTracker.Backend.Application.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="PublishedAvailabilityState"/> (ADR-0045 section 3): the state is served from its boundary until
///              the next one and not a moment longer, so a computation that never succeeds leaves nothing published after the next boundary.
/// </summary>
public sealed class PublishedAvailabilityStateTests
{
	#region Static Instances
	/// <summary>
	/// The boundary of the state of the tests.
	/// </summary>
	private static readonly DateTimeOffset AsOf = new(2026, 12, 18, 14, 30, 0, TimeSpan.Zero);
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that nothing is published before the first computation.
	/// </summary>
	[Fact]
	public void Read_BeforeAnyPublication_ShouldGiveNothing()
	{
		new PublishedAvailabilityState().Read(AsOf).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a state is served from its boundary up to the next one, excluded.
	/// </summary>
	[Fact]
	public void Read_BetweenTheBoundaries_ShouldServeTheState()
	{
		var holder = new PublishedAvailabilityState();
		var state = State();
		holder.Publish(state);

		holder.Read(AsOf).Should().BeSameAs(state);
		holder.Read(AsOf.AddMinutes(9).AddSeconds(59)).Should().BeSameAs(state);
		holder.Read(AsOf.AddMinutes(10)).Should().BeNull("the next boundary passed without a new state");
		holder.Read(AsOf.AddHours(3)).Should().BeNull();
	}

	/// <summary>
	/// Verifies that clearing removes the state at once.
	/// </summary>
	[Fact]
	public void Clear_ShouldRemoveTheState()
	{
		var holder = new PublishedAvailabilityState();
		holder.Publish(State());

		holder.Clear();

		holder.Read(AsOf).Should().BeNull();
	}

	/// <summary>
	/// Verifies that a missing state is refused.
	/// </summary>
	[Fact]
	public void Publish_Null_ShouldThrow()
	{
		((Action)(() => new PublishedAvailabilityState().Publish(null!))).Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a state for one area with one available segment.
	/// </summary>
	/// <returns>The state.</returns>
	private static PublishedAvailability State()
	{
		return new PublishedAvailability(AsOf, AsOf.AddMinutes(10), new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal) { ["ixelles"] = ["seg"] });
	}
	#endregion
}
