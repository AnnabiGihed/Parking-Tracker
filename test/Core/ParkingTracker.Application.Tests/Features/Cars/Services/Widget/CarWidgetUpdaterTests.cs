using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Cars.Abstractions;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;

namespace ParkingTracker.Application.Tests.Features.Cars.Services.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarWidgetUpdater"/>: nothing is read without a widget, a later request wins, a sign-out wins
///              over a drawing in progress, and sign-in and the plan are followed.
/// </summary>
public sealed class CarWidgetUpdaterTests : IDisposable
{
	#region Static Instances
	/// <summary>
	/// The moment of the tests.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 11, 16, 5, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// The tokens of a signed-in user.
	/// </summary>
	private static readonly SessionTokens Tokens = new("access", Now.AddHours(1), "refresh");
	#endregion

	#region Fields
	/// <summary>
	/// The widgets substitute.
	/// </summary>
	private readonly IParkedCarWidget widget = Substitute.For<IParkedCarWidget>();

	/// <summary>
	/// The reader substitute.
	/// </summary>
	private readonly ICarWidgetReader reader = Substitute.For<ICarWidgetReader>();

	/// <summary>
	/// The token store substitute.
	/// </summary>
	private readonly ISessionTokenStore sessions = Substitute.For<ISessionTokenStore>();

	/// <summary>
	/// The planner substitute.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner = Substitute.For<IMoveCarAlertPlanner>();

	/// <summary>
	/// The states drawn, in order.
	/// </summary>
	private readonly List<string> drawn = [];

	/// <summary>
	/// The updater under test.
	/// </summary>
	private readonly CarWidgetUpdater updater;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarWidgetUpdaterTests"/> class with one placed widget and no parked car.
	/// </summary>
	public CarWidgetUpdaterTests()
	{
		widget.IsPlaced.Returns(true);
		widget.When(target => target.Show(Arg.Any<CarWidgetText>(), Arg.Any<DateTimeOffset?>())).Do(call => drawn.Add(call.Arg<CarWidgetText>().Status));
		sessions.GetAsync(Arg.Any<CancellationToken>()).Returns(Tokens);
		reader.ReadAsync(Arg.Any<CancellationToken>()).Returns(new CarWidgetContent(CarWidgetState.NoCar, NextChange: Now.AddHours(1)));
		updater = new CarWidgetUpdater(widget, reader, sessions, planner, new FakeTimeProvider(Now), NullLogger<CarWidgetUpdater>.Instance);
	}
	#endregion

	#region Refresh Tests
	/// <summary>
	/// Verifies that a refresh draws the content with its next change.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_ShouldDrawWithTheNextChange()
	{
		await updater.RefreshAsync();

		widget.Received(1).Show(Arg.Is<CarWidgetText>(text => text.Status == "No parked car"), Now.AddHours(1));
	}

	/// <summary>
	/// Verifies that without a widget nothing is read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_NoWidgetPlaced_ShouldReadNothing()
	{
		widget.IsPlaced.Returns(false);

		await updater.RefreshAsync();

		await reader.DidNotReceiveWithAnyArgs().ReadAsync(default);
		drawn.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that an answer overtaken by a later request is not drawn, and that both callers wait for the later answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_Overlapping_ShouldDrawTheLaterAnswerOnly()
	{
		var slow = new TaskCompletionSource<CarWidgetContent>();
		reader.ReadAsync(Arg.Any<CancellationToken>()).Returns(slow.Task, Task.FromResult(new CarWidgetContent(CarWidgetState.NoCar)));

		var first = updater.RefreshAsync();
		var second = updater.RefreshAsync();
		first.IsCompleted.Should().BeFalse();
		slow.SetResult(new CarWidgetContent(CarWidgetState.Unavailable));
		await Task.WhenAll(first, second);

		drawn.Should().Equal("No parked car");
	}

	/// <summary>
	/// Verifies that a failed drawing still draws the request that came while it was read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_FailureWithALaterRequest_ShouldDrawTheLaterAnswer()
	{
		var slow = new TaskCompletionSource<CarWidgetContent>();
		reader.ReadAsync(Arg.Any<CancellationToken>()).Returns(slow.Task, Task.FromResult(new CarWidgetContent(CarWidgetState.NoCar)));

		var first = updater.RefreshAsync();
		var second = updater.RefreshAsync();
		slow.SetException(new InvalidOperationException("widget"));
		await Task.WhenAll(first, second);

		drawn.Should().Equal("No parked car");
	}

	/// <summary>
	/// Verifies that a failure reaches no caller and that a later refresh still draws.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RefreshAsync_Failure_ShouldNotBlockLaterRefreshes()
	{
		reader.ReadAsync(Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("widget"));
		await updater.RefreshAsync();
		reader.ReadAsync(Arg.Any<CancellationToken>()).Returns(new CarWidgetContent(CarWidgetState.NoCar));

		await updater.RefreshAsync();

		drawn.Should().Equal("No parked car");
	}
	#endregion

	#region Session Tests
	/// <summary>
	/// Verifies that a sign-out during a drawing is shown at once and that the drawing never brings the car back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignOut_DuringADrawing_ShouldWin()
	{
		var slow = new TaskCompletionSource<CarWidgetContent>();
		reader.ReadAsync(Arg.Any<CancellationToken>()).Returns(slow.Task, Task.FromResult(new CarWidgetContent(CarWidgetState.SignedOut)));
		var refresh = updater.RefreshAsync();

		sessions.GetAsync(Arg.Any<CancellationToken>()).Returns((SessionTokens?)null);
		sessions.SessionChanged += Raise.Event();
		drawn.Should().Equal("Sign in to see your car");
		slow.SetResult(new CarWidgetContent(CarWidgetState.Parked, "Rue des Tilleuls Bleus"));
		await refresh;

		drawn.Should().Equal("Sign in to see your car", "Sign in to see your car");
	}

	/// <summary>
	/// Verifies that a sign-in draws again and that renewed tokens of the same session do not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_ShouldDrawOnceAndIgnoreRenewedTokens()
	{
		sessions.SessionChanged += Raise.Event();
		sessions.SessionChanged += Raise.Event();

		await reader.ReceivedWithAnyArgs(1).ReadAsync(default);
	}

	/// <summary>
	/// Verifies that a changed plan of the alerts draws again, and that a disposed updater listens no more.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task PlanChanged_ShouldDrawUntilDisposed()
	{
		planner.Changed += Raise.Event();
		updater.Dispose();
		planner.Changed += Raise.Event();

		await reader.ReceivedWithAnyArgs(1).ReadAsync(default);
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		updater.Dispose();
	}
	#endregion
}
