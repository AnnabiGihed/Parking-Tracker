using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.ViewModels.Features.Shared.TestHooks;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ViewModels.Tests.Features.Shared.TestHooks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="ParkingDetectionHooks"/>: an injected transition reaches the detector through the watcher, an
///              unknown activity is refused, and the state tells the mode and what the detector waits for.
/// </summary>
public sealed class ParkingDetectionHooksTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The fake clock the hooks and the watcher read.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 11, 17, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The provider behind the watcher.
	/// </summary>
	private readonly ServiceProvider provider = new ServiceCollection().AddScoped(_ => Substitute.For<ISender>()).BuildServiceProvider();

	/// <summary>
	/// The watcher the hooks talk to.
	/// </summary>
	private readonly ParkingWatcher watcher;

	/// <summary>
	/// The hooks under test.
	/// </summary>
	private readonly ParkingDetectionHooks hooks;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDetectionHooksTests"/> class.
	/// </summary>
	public ParkingDetectionHooksTests()
	{
		watcher = new ParkingWatcher(provider.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<ParkingWatcher>.Instance, Substitute.For<ISettingsStore>(), new DetectionDiagnostics(clock));
		hooks = new ParkingDetectionHooks(watcher, clock);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		provider.Dispose();
	}
	#endregion

	#region Hook Tests
	/// <summary>
	/// Verifies that an injected in-vehicle transition reaches the detector: the state says so and the mode rule wants Active.
	/// </summary>
	[Fact]
	public void InjectTransition_InVehicleEnter_ShouldReachTheDetector()
	{
		var state = hooks.InjectTransition("InVehicle", entered: true);

		state.InVehicle.Should().BeTrue();
		state.Waiting.Should().Be("no confirmed trip yet");
		watcher.DecideMode(null).Should().Be(ParkingTrackingMode.Active);
	}

	/// <summary>
	/// Verifies that the state shows the mode the service reported.
	/// </summary>
	[Fact]
	public void ParkingState_AfterTheServiceReportedAMode_ShouldShowIt()
	{
		watcher.NoteAppliedMode(ParkingTrackingMode.Active, "test");

		hooks.ParkingState().Mode.Should().Be("Active");
	}

	/// <summary>
	/// Verifies that an unknown activity name is refused.
	/// </summary>
	[Fact]
	public void InjectTransition_UnknownActivity_ShouldThrow()
	{
		var act = () => hooks.InjectTransition("Flying", entered: true);

		act.Should().Throw<ArgumentException>();
	}

	/// <summary>
	/// Verifies that the guard clauses refuse missing arguments.
	/// </summary>
	[Fact]
	public void Constructor_NullArguments_ShouldThrow()
	{
		var noWatcher = () => new ParkingDetectionHooks(null!, clock); // null on purpose: proves the guard clause rejects it
		var noClock = () => new ParkingDetectionHooks(watcher, null!); // null on purpose: proves the guard clause rejects it

		noWatcher.Should().Throw<ArgumentNullException>();
		noClock.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
