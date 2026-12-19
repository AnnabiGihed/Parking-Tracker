using NSubstitute;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.ViewModels.Features.Availability;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AvailabilitySharingViewModel"/>: off by default, the sheet the first time, only the confirmation turns
///              sharing on, closing the sheet leaves it off, a failed save shows a message and the value of the server, and the switch is hidden
///              when the server does not offer sharing unless it is already on.
/// </summary>
public sealed class AvailabilitySharingViewModelTests
{
	#region Test Infrastructure
	/// <summary>
	/// The consent the view model reads and saves.
	/// </summary>
	private readonly IAvailabilityConsent consent = Substitute.For<IAvailabilityConsent>();

	/// <summary>
	/// The client configuration, which offers sharing unless a test says otherwise.
	/// </summary>
	private readonly IClientConfigProvider config = Substitute.For<IClientConfigProvider>();

	/// <summary>
	/// Builds the view model over the substitutes, with the consent the server holds.
	/// </summary>
	/// <param name="isOn">Whether the server holds the consent as on.</param>
	/// <param name="version">The version of the notice the server holds.</param>
	/// <param name="offered">Whether the server offers sharing.</param>
	/// <returns>The view model, loaded.</returns>
	private async Task<AvailabilitySharingViewModel> BuildAsync(bool isOn = false, string? version = null, bool offered = true)
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { Availability = offered });
		consent.RefreshAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new AvailabilityConsentState(isOn, version)));
		consent.SetAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		var viewModel = new AvailabilitySharingViewModel(consent, config);
		await viewModel.LoadAsync().ConfigureAwait(false);
		return viewModel;
	}
	#endregion

	#region Switch Tests
	/// <summary>
	/// Verifies that sharing is off by default and nothing is saved by loading.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_Default_ShouldBeOffAndSaveNothing()
	{
		using var viewModel = await BuildAsync();

		viewModel.IsOn.Should().BeFalse();
		viewModel.IsOpen.Should().BeFalse();
		await consent.DidNotReceiveWithAnyArgs().SetAsync(default, default);
	}

	/// <summary>
	/// Verifies that the first switch on opens the sheet and saves nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Switch_FirstTimeOn_ShouldOpenTheSheetAndSaveNothing()
	{
		using var viewModel = await BuildAsync();

		await viewModel.SwitchAsync(true);

		viewModel.IsOpen.Should().BeTrue();
		viewModel.IsOn.Should().BeFalse();
		await consent.DidNotReceiveWithAnyArgs().SetAsync(default, default);
	}

	/// <summary>
	/// Verifies that only the confirmation turns sharing on, and that it closes the sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_AfterTheSheet_ShouldSaveOn()
	{
		using var viewModel = await BuildAsync();
		await viewModel.SwitchAsync(true);

		await viewModel.ConfirmAsync();

		viewModel.IsOn.Should().BeTrue();
		viewModel.IsOpen.Should().BeFalse();
		await consent.Received(1).SetAsync(true, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that closing the sheet leaves sharing off, saves nothing and redraws the switch at the saved value.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Close_Sheet_ShouldLeaveItOffAndRedrawTheSwitch()
	{
		using var viewModel = await BuildAsync();
		await viewModel.SwitchAsync(true);
		var generation = viewModel.SwitchGeneration;

		viewModel.Close();

		viewModel.IsOn.Should().BeFalse();
		viewModel.IsOpen.Should().BeFalse();
		viewModel.SwitchGeneration.Should().BeGreaterThan(generation);
		await consent.DidNotReceiveWithAnyArgs().SetAsync(default, default);
	}

	/// <summary>
	/// Verifies that a failed save after the confirmation keeps the sheet open with the message, and that a second try can save.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_SaveFails_ShouldKeepTheSheetOpenAndAllowARetry()
	{
		using var viewModel = await BuildAsync();
		await viewModel.SwitchAsync(true);
		consent.SetAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")), Result.Success());

		await viewModel.ConfirmAsync();
		viewModel.IsOpen.Should().BeTrue();
		viewModel.ErrorText.Should().Be(AvailabilityTexts.SaveFailed);
		await viewModel.ConfirmAsync();

		viewModel.IsOpen.Should().BeFalse();
		viewModel.IsOn.Should().BeTrue();
		viewModel.ErrorText.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a second confirmation while the first save runs is ignored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Confirm_WhileSaving_ShouldIgnoreASecondCall()
	{
		using var viewModel = await BuildAsync();
		await viewModel.SwitchAsync(true);
		var save = new TaskCompletionSource<Result>();
		consent.SetAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(save.Task);

		var first = viewModel.ConfirmAsync();
		await viewModel.ConfirmAsync();
		save.SetResult(Result.Success());
		await first;

		await consent.Received(1).SetAsync(true, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that when the notice of the current version was accepted before, the switch saves at once, without the sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Switch_NoticeAlreadyAccepted_ShouldSaveWithoutTheSheet()
	{
		using var viewModel = await BuildAsync(isOn: false, version: AvailabilityRules.NoticeVersion);

		await viewModel.SwitchAsync(true);

		viewModel.IsOpen.Should().BeFalse();
		viewModel.IsOn.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that switching off saves at once and needs no sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Switch_Off_ShouldSaveAtOnce()
	{
		using var viewModel = await BuildAsync(isOn: true, version: AvailabilityRules.NoticeVersion);

		await viewModel.SwitchAsync(false);

		viewModel.IsOn.Should().BeFalse();
		await consent.Received(1).SetAsync(false, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed save shows the message and leaves the switch at the value of the server.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Switch_SaveFails_ShouldShowMessageAndKeepTheServerValue()
	{
		using var viewModel = await BuildAsync(isOn: true, version: AvailabilityRules.NoticeVersion);
		consent.SetAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("x", "y")));
		var generation = viewModel.SwitchGeneration;

		await viewModel.SwitchAsync(false);

		viewModel.IsOn.Should().BeTrue();
		viewModel.ErrorText.Should().Be(AvailabilityTexts.SaveFailed);
		viewModel.SwitchGeneration.Should().BeGreaterThan(generation);
	}
	#endregion

	#region Visibility Tests
	/// <summary>
	/// Verifies that the switch is hidden when the server does not offer sharing and it is off, and shown when it is already on.
	/// </summary>
	/// <param name="offered">Whether the server offers sharing.</param>
	/// <param name="isOn">Whether sharing is on.</param>
	/// <param name="expected">Whether the switch is shown.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true, false, true)]
	[InlineData(false, false, false)]
	[InlineData(false, true, true)]
	public async Task IsVisible_ShouldFollowTheOfferUnlessAlreadyOn(bool offered, bool isOn, bool expected)
	{
		using var viewModel = await BuildAsync(isOn, AvailabilityRules.NoticeVersion, offered);

		viewModel.IsVisible.Should().Be(expected);
	}

	/// <summary>
	/// Verifies that an older server without the consent fields leaves the switch off and usable.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_ReadFails_ShouldLeaveTheSwitchOff()
	{
		config.Current.Returns(ClientConfigSnapshot.Default with { Availability = true });
		consent.RefreshAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<AvailabilityConsentState>(new Error("x", "y")));
		using var viewModel = new AvailabilitySharingViewModel(consent, config);

		await viewModel.LoadAsync();

		viewModel.IsOn.Should().BeFalse();
	}
	#endregion
}
