using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Appearance;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The colour scheme choice of the user (follow the phone, light or dark): reads it from the saved settings at
///              start-up, saves a new choice and raises <see cref="ViewModelBase.Changed"/> so that the shell applies it to the page.
///              It also drives the small sheet of the Account tab where the choice is made, through <see cref="IDialogViewModel"/>, so this
///              class never references Radzen. It knows no browser: the shell turns <see cref="Mode"/> into the theme of the page.
/// </summary>
public sealed class AppearanceViewModel : ViewModelBase, IDialogViewModel
{
	#region Static Instances
	/// <summary>
	/// The choices the sheet offers, in the order it shows them.
	/// </summary>
	public static readonly IReadOnlyList<AppearanceMode> Choices = [AppearanceMode.FollowPhone, AppearanceMode.Light, AppearanceMode.Dark];
	#endregion

	#region Fields
	/// <summary>
	/// Port to the saved settings, which keep the choice.
	/// </summary>
	private readonly ISettingsStore settings;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AppearanceViewModel"/> class.
	/// </summary>
	/// <param name="settings">Keeps the choice.</param>
	public AppearanceViewModel(ISettingsStore settings)
	{
		this.settings = settings;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the colour scheme chosen; it follows the phone until the saved choice is read.
	/// </summary>
	public AppearanceMode Mode { get; private set; } = AppearanceMode.FollowPhone;

	/// <inheritdoc />
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets the words for the choice in use, for the row of the Account tab.
	/// </summary>
	public string ModeText => TextOf(Mode);

	/// <summary>
	/// Gets the theme name the page uses for <see cref="Mode"/>: <c>light</c> or <c>dark</c>, or <see langword="null"/> to follow the phone.
	/// </summary>
	public string? ThemeName => Mode switch
	{
		AppearanceMode.Light => "light",
		AppearanceMode.Dark => "dark",
		_ => null,
	};
	#endregion

	#region Public Methods
	/// <summary>
	/// Gives the words for a choice.
	/// </summary>
	/// <param name="mode">The choice.</param>
	/// <returns>"Follow phone", "Light" or "Dark", in the language of the screen.</returns>
	public static string TextOf(AppearanceMode mode)
	{
		return mode switch
		{
			AppearanceMode.Light => AppearanceTexts.Light,
			AppearanceMode.Dark => AppearanceTexts.Dark,
			_ => AppearanceTexts.FollowPhone,
		};
	}

	/// <summary>
	/// Opens the sheet where the choice is made.
	/// </summary>
	public void Open()
	{
		IsOpen = true;
		NotifyChanged();
	}

	/// <inheritdoc />
	public void Close()
	{
		IsOpen = false;
		NotifyChanged();
	}

	/// <summary>
	/// Reads the saved choice. A choice that cannot be read leaves the phone's scheme in place, because a colour scheme is not worth stopping the app for.
	/// </summary>
	/// <returns>A task that completes when the choice was read.</returns>
	public async Task LoadAsync()
	{
		try
		{
			Mode = await settings.GetAppearanceAsync().ConfigureAwait(false);
		}
		catch (IOException)
		{
			Mode = AppearanceMode.FollowPhone;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Saves a new choice and shows it.
	/// </summary>
	/// <param name="mode">The scheme to use.</param>
	/// <returns>A task that completes when the choice was saved.</returns>
	public async Task SetModeAsync(AppearanceMode mode)
	{
		await settings.SaveAppearanceAsync(mode).ConfigureAwait(false);
		Mode = mode;
		NotifyChanged();
	}
	#endregion
}
