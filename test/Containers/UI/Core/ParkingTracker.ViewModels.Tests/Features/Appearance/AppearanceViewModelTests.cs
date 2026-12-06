using NSubstitute;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.ViewModels.Features.Appearance;
using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.ViewModels.Tests.Features.Appearance;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AppearanceViewModel"/> and the saved form of the choice: it follows the phone by default, reads
///              and saves the choice, names the theme the page uses, and keeps the phone's scheme when the read fails.
/// </summary>
public sealed class AppearanceViewModelTests
{
	#region Load Tests
	/// <summary>
	/// Verifies that before anything is read the view model follows the phone, with no theme name.
	/// </summary>
	[Fact]
	public void New_ShouldFollowThePhone()
	{
		var viewModel = new AppearanceViewModel(Substitute.For<ISettingsStore>());

		viewModel.Mode.Should().Be(AppearanceMode.FollowPhone);
		viewModel.ThemeName.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the saved choice is read, named for the page and announced.
	/// </summary>
	/// <param name="mode">The saved choice.</param>
	/// <param name="themeName">The theme name expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(AppearanceMode.FollowPhone, null)]
	[InlineData(AppearanceMode.Light, "light")]
	[InlineData(AppearanceMode.Dark, "dark")]
	public async Task Load_SavedChoice_ShouldSetModeAndThemeName(AppearanceMode mode, string? themeName)
	{
		var settings = Substitute.For<ISettingsStore>();
		settings.GetAppearanceAsync().Returns(mode);
		var viewModel = new AppearanceViewModel(settings);
		var changes = 0;
		viewModel.Changed += (_, _) => changes++;

		await viewModel.LoadAsync();

		viewModel.Mode.Should().Be(mode);
		viewModel.ThemeName.Should().Be(themeName);
		changes.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a choice that cannot be read leaves the phone's scheme in place.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_ReadFails_ShouldFollowThePhone()
	{
		var settings = Substitute.For<ISettingsStore>();
		settings.GetAppearanceAsync().Returns<AppearanceMode>(_ => throw new IOException("storage"));
		var viewModel = new AppearanceViewModel(settings);

		await viewModel.LoadAsync();

		viewModel.Mode.Should().Be(AppearanceMode.FollowPhone);
	}
	#endregion

	#region Set Tests
	/// <summary>
	/// Verifies that a new choice is saved, shown and announced.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SetMode_Dark_ShouldSaveAndAnnounce()
	{
		var settings = Substitute.For<ISettingsStore>();
		var viewModel = new AppearanceViewModel(settings);
		var changes = 0;
		viewModel.Changed += (_, _) => changes++;

		await viewModel.SetModeAsync(AppearanceMode.Dark);

		await settings.Received(1).SaveAppearanceAsync(AppearanceMode.Dark);
		viewModel.ThemeName.Should().Be("dark");
		changes.Should().Be(1);
	}
	#endregion

	#region Sheet Tests
	/// <summary>
	/// Verifies that the sheet opens and closes like a dialog, announcing each change once.
	/// </summary>
	[Fact]
	public void OpenAndClose_ShouldToggleTheSheetAndAnnounce()
	{
		var viewModel = new AppearanceViewModel(Substitute.For<ISettingsStore>());
		var changes = 0;
		viewModel.Changed += (_, _) => changes++;

		viewModel.Open();
		var openedWhile = viewModel.IsOpen;
		viewModel.Close();

		openedWhile.Should().BeTrue();
		viewModel.IsOpen.Should().BeFalse();
		changes.Should().Be(2);
	}

	/// <summary>
	/// Verifies the words of each choice and that the sheet offers the three choices in order.
	/// </summary>
	[Fact]
	public void TextOf_Choices_ShouldWriteWordsInTheOrderOfTheSheet()
	{
		AppearanceViewModel.Choices.Select(AppearanceViewModel.TextOf).Should().Equal("Follow phone", "Light", "Dark");
	}

	/// <summary>
	/// Verifies that the row of the Account tab shows the words of the choice in use.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ModeText_ChoiceMade_ShouldFollowIt()
	{
		var viewModel = new AppearanceViewModel(Substitute.For<ISettingsStore>());

		await viewModel.SetModeAsync(AppearanceMode.Light);

		viewModel.ModeText.Should().Be("Light");
	}
	#endregion

	#region Saved Form Tests
	/// <summary>
	/// Verifies the text kept for each choice and that an unknown or missing text follows the phone.
	/// </summary>
	/// <param name="text">The saved text.</param>
	/// <param name="mode">The choice expected.</param>
	[Theory]
	[InlineData("light", AppearanceMode.Light)]
	[InlineData("dark", AppearanceMode.Dark)]
	[InlineData("auto", AppearanceMode.FollowPhone)]
	[InlineData("purple", AppearanceMode.FollowPhone)]
	[InlineData(null, AppearanceMode.FollowPhone)]
	public void ParseAppearance_Text_ShouldGiveTheChoice(string? text, AppearanceMode mode)
	{
		SettingsJson.ParseAppearance(text).Should().Be(mode);
	}

	/// <summary>
	/// Verifies that every choice survives being written and read.
	/// </summary>
	/// <param name="mode">The choice to write.</param>
	[Theory]
	[InlineData(AppearanceMode.FollowPhone)]
	[InlineData(AppearanceMode.Light)]
	[InlineData(AppearanceMode.Dark)]
	public void SerializeAppearance_ThenParse_ShouldRoundTrip(AppearanceMode mode)
	{
		SettingsJson.ParseAppearance(SettingsJson.SerializeAppearance(mode)).Should().Be(mode);
	}
	#endregion
}
