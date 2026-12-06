using NSubstitute;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.ViewModels.Features.Navigation;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.ViewModels.Tests.Features.Navigation;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="NavigationAppViewModel"/> and the saved form of the choice: Waze by default, the saved choice read
///              and saved, the other application for the text button, the sheet opening and closing, and a read that fails.
/// </summary>
public sealed class NavigationAppViewModelTests
{
	#region Choice Tests
	/// <summary>
	/// Verifies that before anything is read the choice is Waze and the other application is Google Maps.
	/// </summary>
	[Fact]
	public void New_ShouldChooseWazeAndOfferGoogleMaps()
	{
		var viewModel = new NavigationAppViewModel(Substitute.For<ISettingsStore>());

		viewModel.Choice.Should().Be(NavigationApp.Waze);
		viewModel.Other.Should().Be(NavigationApp.GoogleMaps);
		viewModel.ChoiceText.Should().Be("Waze");
	}

	/// <summary>
	/// Verifies that the saved choice is read and announced, and that the other application follows it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_GoogleMapsSaved_ShouldChooseItAndOfferWaze()
	{
		var settings = Substitute.For<ISettingsStore>();
		settings.GetNavigationAppAsync().Returns(NavigationApp.GoogleMaps);
		var viewModel = new NavigationAppViewModel(settings);
		var changes = 0;
		viewModel.Changed += (_, _) => changes++;

		await viewModel.LoadAsync();

		viewModel.Choice.Should().Be(NavigationApp.GoogleMaps);
		viewModel.Other.Should().Be(NavigationApp.Waze);
		viewModel.ChoiceText.Should().Be("Google Maps");
		changes.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a choice that cannot be read leaves Waze in place.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_ReadFails_ShouldKeepWaze()
	{
		var settings = Substitute.For<ISettingsStore>();
		settings.GetNavigationAppAsync().Returns<NavigationApp>(_ => throw new IOException("storage"));
		var viewModel = new NavigationAppViewModel(settings);

		await viewModel.LoadAsync();

		viewModel.Choice.Should().Be(NavigationApp.Waze);
	}

	/// <summary>
	/// Verifies that a new choice is saved, shown and announced.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Set_GoogleMaps_ShouldSaveAndAnnounce()
	{
		var settings = Substitute.For<ISettingsStore>();
		var viewModel = new NavigationAppViewModel(settings);
		var changes = 0;
		viewModel.Changed += (_, _) => changes++;

		await viewModel.SetAsync(NavigationApp.GoogleMaps);

		await settings.Received(1).SaveNavigationAppAsync(NavigationApp.GoogleMaps);
		viewModel.Choice.Should().Be(NavigationApp.GoogleMaps);
		changes.Should().Be(1);
	}
	#endregion

	#region Sheet Tests
	/// <summary>
	/// Verifies that the sheet opens and closes like a dialog, announcing each change once, and offers the two applications in order.
	/// </summary>
	[Fact]
	public void OpenAndClose_ShouldToggleTheSheetAndAnnounce()
	{
		var viewModel = new NavigationAppViewModel(Substitute.For<ISettingsStore>());
		var changes = 0;
		viewModel.Changed += (_, _) => changes++;

		viewModel.Open();
		var openedWhile = viewModel.IsOpen;
		viewModel.Close();

		openedWhile.Should().BeTrue();
		viewModel.IsOpen.Should().BeFalse();
		changes.Should().Be(2);
		NavigationAppViewModel.Choices.Select(NavigationAppViewModel.TextOf).Should().Equal("Waze", "Google Maps");
	}
	#endregion

	#region Saved Form Tests
	/// <summary>
	/// Verifies the text kept for each application and that an unknown or missing text is Waze.
	/// </summary>
	/// <param name="text">The saved text.</param>
	/// <param name="app">The choice expected.</param>
	[Theory]
	[InlineData("gmaps", NavigationApp.GoogleMaps)]
	[InlineData("waze", NavigationApp.Waze)]
	[InlineData("apple", NavigationApp.Waze)]
	[InlineData(null, NavigationApp.Waze)]
	public void ParseNavigationApp_Text_ShouldGiveTheChoice(string? text, NavigationApp app)
	{
		SettingsJson.ParseNavigationApp(text).Should().Be(app);
	}

	/// <summary>
	/// Verifies that every application survives being written and read.
	/// </summary>
	/// <param name="app">The choice to write.</param>
	[Theory]
	[InlineData(NavigationApp.Waze)]
	[InlineData(NavigationApp.GoogleMaps)]
	public void SerializeNavigationApp_ThenParse_ShouldRoundTrip(NavigationApp app)
	{
		SettingsJson.ParseNavigationApp(SettingsJson.SerializeNavigationApp(app)).Should().Be(app);
	}
	#endregion
}
