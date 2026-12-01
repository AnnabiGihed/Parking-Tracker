using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;

namespace ParkingTracker.Application.Tests.Features.ParkingDetection.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="ActivityPermissionPrompter"/>: the question is asked once, while the alerts run and the app is
///              on screen, and never when it was asked before or the permission is granted.
/// </summary>
public sealed class ActivityPermissionPrompterTests
{
	#region Test Infrastructure
	/// <summary>
	/// Builds the prompter over substitutes.
	/// </summary>
	/// <param name="asked">Whether the question was shown before.</param>
	/// <param name="granted">Whether the permission is granted.</param>
	/// <param name="visible">Whether the app is on screen.</param>
	/// <param name="permissions">The substitute of the permission.</param>
	/// <returns>The prompter.</returns>
	private static ActivityPermissionPrompter Build(bool asked, bool granted, bool visible, out IActivityRecognitionPermissions permissions)
	{
		return Build(asked, granted, visible, out permissions, out _, out _);
	}

	/// <summary>
	/// Builds the prompter over substitutes, with the service and the coordinator it restarts after a grant.
	/// </summary>
	/// <param name="asked">Whether the question was shown before.</param>
	/// <param name="granted">Whether the permission is granted.</param>
	/// <param name="visible">Whether the app is on screen.</param>
	/// <param name="permissions">The substitute of the permission.</param>
	/// <param name="service">The substitute of the background service.</param>
	/// <param name="coordinator">The substitute of the coordinator.</param>
	/// <returns>The prompter.</returns>
	private static ActivityPermissionPrompter Build(bool asked, bool granted, bool visible, out IActivityRecognitionPermissions permissions, out IParkingWatchService service, out IParkingAlertCoordinator coordinator)
	{
		permissions = Substitute.For<IActivityRecognitionPermissions>();
		permissions.WasAskedAsync(Arg.Any<CancellationToken>()).Returns(asked);
		permissions.IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(granted);
		var visibility = Substitute.For<IAppVisibility>();
		visibility.IsVisible.Returns(visible);
		service = Substitute.For<IParkingWatchService>();
		coordinator = Substitute.For<IParkingAlertCoordinator>();
		return new ActivityPermissionPrompter(permissions, visibility, service, coordinator);
	}
	#endregion

	#region Ask Tests
	/// <summary>
	/// Verifies that the question is shown when the alerts run, the app is on screen and the user was never asked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AskOnce_NeverAskedAlertsRunningOnScreen_ShouldAsk()
	{
		var prompter = Build(asked: false, granted: false, visible: true, out var permissions);

		(await prompter.AskOnceAsync(alertsRunning: true)).Should().BeTrue();

		await permissions.Received(1).RequestAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that after a grant from the question the service is stopped and started again, so that it registers the activity
	/// transitions now, and that a refusal leaves it alone.
	/// </summary>
	/// <param name="answer">Whether the user allowed it.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AskOnce_AfterTheAnswer_ShouldRestartTheServiceOnlyWhenGranted(bool answer)
	{
		var prompter = Build(asked: false, granted: false, visible: true, out var permissions, out var service, out var coordinator);
		permissions.RequestAsync(Arg.Any<CancellationToken>()).Returns(answer);

		await prompter.AskOnceAsync(alertsRunning: true);

		await service.Received(answer ? 1 : 0).StopAsync(Arg.Any<CancellationToken>());
		await coordinator.Received(answer ? 1 : 0).ApplyAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that two moments that ask at once, the start of the app and its return, show the question once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task AskOnce_TwoCallsAtOnce_ShouldAskOnce()
	{
		var prompter = Build(asked: false, granted: false, visible: true, out var permissions);
		var asked = false;
		var answer = new TaskCompletionSource<bool>();
		permissions.WasAskedAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult(asked));
		permissions.RequestAsync(Arg.Any<CancellationToken>()).Returns(_ =>
		{
			asked = true;
			return answer.Task;
		});

		var first = prompter.AskOnceAsync(alertsRunning: true);
		var second = prompter.AskOnceAsync(alertsRunning: true);
		answer.SetResult(false);
		var results = await Task.WhenAll(first, second);

		results.Count(shown => shown).Should().Be(1);
		await permissions.Received(1).RequestAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that nothing is asked after a refusal or a grant, when the alerts do not run, or when the app is not on screen.
	/// </summary>
	/// <param name="asked">Whether the question was shown before.</param>
	/// <param name="granted">Whether the permission is granted.</param>
	/// <param name="visible">Whether the app is on screen.</param>
	/// <param name="running">Whether the alerts run.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true, false, true, true)]
	[InlineData(false, true, true, true)]
	[InlineData(false, false, false, true)]
	[InlineData(false, false, true, false)]
	public async Task AskOnce_AlreadyAskedGrantedHiddenOrAlertsOff_ShouldNotAsk(bool asked, bool granted, bool visible, bool running)
	{
		var prompter = Build(asked, granted, visible, out var permissions);

		(await prompter.AskOnceAsync(running)).Should().BeFalse();

		await permissions.DidNotReceive().RequestAsync(Arg.Any<CancellationToken>());
	}
	#endregion
}
