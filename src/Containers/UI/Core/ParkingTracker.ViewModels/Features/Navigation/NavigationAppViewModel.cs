using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.ViewModels.Features.Navigation;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The navigation application the user chose (Waze or Google Maps), which "Go there" on the nearest-spot card opens
///              (ui-design.md section 5.5): reads it from the saved settings at start-up, saves a new choice and raises
///              <see cref="ViewModelBase.Changed"/>. It also drives the small sheet of the Account tab where the choice is made, through
///              <see cref="IDialogViewModel"/>, so this class never references Radzen.
/// </summary>
public sealed class NavigationAppViewModel : ViewModelBase, IDialogViewModel
{
	#region Static Instances
	/// <summary>
	/// The choices the sheet offers, in the order it shows them.
	/// </summary>
	public static readonly IReadOnlyList<NavigationApp> Choices = [NavigationApp.Waze, NavigationApp.GoogleMaps];
	#endregion

	#region Fields
	/// <summary>
	/// Port to the saved settings, which keep the choice.
	/// </summary>
	private readonly ISettingsStore settings;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="NavigationAppViewModel"/> class.
	/// </summary>
	/// <param name="settings">Keeps the choice.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="settings"/> is <see langword="null"/>.</exception>
	public NavigationAppViewModel(ISettingsStore settings)
	{
		ArgumentNullException.ThrowIfNull(settings);
		this.settings = settings;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the application chosen; Waze until the saved choice is read.
	/// </summary>
	public NavigationApp Choice { get; private set; } = NavigationApp.Waze;

	/// <summary>
	/// Gets the application that was not chosen, which the nearest-spot card offers as a text button.
	/// </summary>
	public NavigationApp Other => Choice == NavigationApp.Waze ? NavigationApp.GoogleMaps : NavigationApp.Waze;

	/// <inheritdoc />
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets the name of the application in use, for the row of the Account tab.
	/// </summary>
	public string ChoiceText => TextOf(Choice);
	#endregion

	#region Public Methods
	/// <summary>
	/// Gives the name of an application.
	/// </summary>
	/// <param name="app">The application.</param>
	/// <returns>"Waze" or "Google Maps".</returns>
	public static string TextOf(NavigationApp app)
	{
		return app == NavigationApp.GoogleMaps ? "Google Maps" : "Waze"; // not-user-text: brand names of the apps are not translated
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
	/// Reads the saved choice. A choice that cannot be read leaves Waze in place, because the application is not worth stopping the app for.
	/// </summary>
	/// <returns>A task that completes when the choice was read.</returns>
	public async Task LoadAsync()
	{
		try
		{
			Choice = await settings.GetNavigationAppAsync().ConfigureAwait(false);
		}
		catch (IOException)
		{
			Choice = NavigationApp.Waze;
		}

		NotifyChanged();
	}

	/// <summary>
	/// Saves a new choice and shows it.
	/// </summary>
	/// <param name="app">The application to use.</param>
	/// <returns>A task that completes when the choice was saved.</returns>
	public async Task SetAsync(NavigationApp app)
	{
		await settings.SaveNavigationAppAsync(app).ConfigureAwait(false);
		Choice = app;
		NotifyChanged();
	}
	#endregion
}
