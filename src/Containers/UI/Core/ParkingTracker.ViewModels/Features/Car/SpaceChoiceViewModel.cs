using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindNearbySpaces;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Shared.Services.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ViewModels.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The map mode in which the driver taps the on-street parking space the parked car stands in, because a phone position
///              is a few metres off. It is offered by itself after a parking and can be asked for later. Nothing changes until
///              "Confirm"; it closes without a change when the driver says the car is not in a marked space, when the car is cleared and
///              when the account data is forgotten. While it is open the map is not moved to the position of the user. A late answer of
///              a load that was closed or replaced is dropped.
/// </summary>
public sealed class SpaceChoiceViewModel : ViewModelBase, IDisposable
{
	#region Constants
	/// <summary>
	/// The largest distance in metres between a tap and a space for the tap to mean that space.
	/// </summary>
	public const double TapReachMetres = 15;
	#endregion

	#region Fields
	/// <summary>
	/// Port to the saved car.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Sends the query of the spaces to the Application.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// Moves the saved car to the chosen space.
	/// </summary>
	private readonly CarViewModel car;

	/// <summary>
	/// The map picker of Home and Work, which owns the map while it is open.
	/// </summary>
	private readonly PlacePickerViewModel picker;

	/// <summary>
	/// The screen that follows the position.
	/// </summary>
	private readonly SpotCheckViewModel spot;

	/// <summary>
	/// Shows why the choice cannot open.
	/// </summary>
	private readonly ToastViewModel toast;

	/// <summary>
	/// Says when the account data must be forgotten.
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// Counts the loads and closes, so that a late answer of an older one is dropped.
	/// </summary>
	private int generation;

	/// <summary>
	/// The car the choice is open for, or whose spaces are being loaded.
	/// </summary>
	private ParkedCar? chosenFor;

	/// <summary>
	/// Whether the Car tab has shown the car the choice was opened for, so that its removal or replacement closes the choice.
	/// </summary>
	private bool carSeen;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SpaceChoiceViewModel"/> class.
	/// </summary>
	/// <param name="settings">Keeps the car.</param>
	/// <param name="sender">Sends the query of the spaces.</param>
	/// <param name="car">Moves the saved car.</param>
	/// <param name="picker">The map picker of Home and Work.</param>
	/// <param name="spot">The screen that follows the position.</param>
	/// <param name="toast">Shows why the choice cannot open.</param>
	/// <param name="resetNotice">Says when the account data must be forgotten.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public SpaceChoiceViewModel(ISettingsStore settings, ISender sender, CarViewModel car, PlacePickerViewModel picker, SpotCheckViewModel spot, ToastViewModel toast, AccountDataResetNotice resetNotice)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(car);
		ArgumentNullException.ThrowIfNull(picker);
		ArgumentNullException.ThrowIfNull(spot);
		ArgumentNullException.ThrowIfNull(toast);
		ArgumentNullException.ThrowIfNull(resetNotice);
		this.settings = settings;
		this.sender = sender;
		this.car = car;
		this.picker = picker;
		this.spot = spot;
		this.toast = toast;
		this.resetNotice = resetNotice;
		car.Changed += OnCarChanged;
		resetNotice.DataReset += OnDataReset;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the question shown on the choice bar.
	/// </summary>
	public static string Title => CarTabTexts.SpaceChoiceTitle;

	/// <summary>
	/// Gets the hint under the question.
	/// </summary>
	public static string Hint => CarTabTexts.SpaceChoiceHint;

	/// <summary>
	/// Gets a value indicating whether the choice is open, so that the map is in choice mode.
	/// </summary>
	public bool IsActive { get; private set; }

	/// <summary>
	/// Gets the space that "Confirm" would move the car to, or <see langword="null"/> while the choice is closed.
	/// </summary>
	public GeoPoint? Selected { get; private set; }

	/// <summary>
	/// Gets the spaces offered, the nearest to the car first; empty while the choice is closed.
	/// </summary>
	public IReadOnlyList<GeoPoint> Spaces { get; private set; } = [];

	/// <summary>
	/// Gets a value indicating whether the chosen space is being saved.
	/// </summary>
	public bool IsSaving { get; private set; }
	#endregion

	#region Public Methods
	/// <summary>
	/// Opens the choice by itself when the saved car has spaces near it; otherwise nothing happens and nothing is said. It does
	/// nothing while the place picker is open, and an open choice for the same car stays as it is.
	/// </summary>
	/// <param name="cancellationToken">Cancels the loading.</param>
	/// <returns>A task with <see langword="true"/> when the choice is open.</returns>
	public Task<bool> OfferAsync(CancellationToken cancellationToken = default) => OpenAsync(false, cancellationToken);

	/// <summary>
	/// Opens the choice because the driver asked for it, and says in a message why it cannot.
	/// </summary>
	/// <param name="cancellationToken">Cancels the loading.</param>
	/// <returns>A task with <see langword="true"/> when the choice is open.</returns>
	public Task<bool> StartAsync(CancellationToken cancellationToken = default) => OpenAsync(true, cancellationToken);

	/// <summary>
	/// Selects the space nearest to a tap on the map; a tap farther than <see cref="TapReachMetres"/> from every space is ignored.
	/// </summary>
	/// <param name="tapped">The place that was tapped.</param>
	public void Pick(GeoPoint tapped)
	{
		if (!IsActive || IsSaving)
		{
			return;
		}

		var nearest = Spaces.MinBy(space => GeoMath.Distance(space, tapped));
		if (GeoMath.Distance(nearest, tapped) > TapReachMetres || Selected == nearest)
		{
			return;
		}

		Selected = nearest;
		NotifyChanged();
	}

	/// <summary>
	/// Moves the car to the selected space and closes the choice. A write that was refused leaves the choice open, so that the driver
	/// can try again; a car that is no longer the one saved closes it.
	/// </summary>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the car was moved and its new place checked, or the driver was told why not.</returns>
	public async Task ConfirmAsync(CancellationToken cancellationToken = default)
	{
		if (!IsActive || IsSaving || Selected is not { } space || chosenFor is not { } expected)
		{
			return;
		}

		var mine = generation;
		IsSaving = true;
		NotifyChanged();
		SpaceMoveOutcome outcome;
		try
		{
			outcome = await car.MoveToSpaceAsync(expected, space, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			IsSaving = false;
			NotifyChanged();
		}

		if (mine != generation || outcome == SpaceMoveOutcome.NotSaved)
		{
			return;
		}

		// The bar closes first: the check of the new place may wait for the network.
		Dismiss();
		if (outcome == SpaceMoveOutcome.Moved)
		{
			await car.RecheckPlaceAsync().ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Closes the choice without changing the car, for "Not in a marked space" and the back button. It is ignored while the chosen
	/// space is being saved.
	/// </summary>
	public void Close()
	{
		if (!IsSaving)
		{
			Dismiss();
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		car.Changed -= OnCarChanged;
		resetNotice.DataReset -= OnDataReset;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the saved car and opens the choice for it. A choice that is still open for an earlier car is replaced.
	/// </summary>
	/// <param name="asked">Whether the driver asked, so that a failure is said.</param>
	/// <param name="cancellationToken">Cancels the loading.</param>
	/// <returns>A task with <see langword="true"/> when the choice is open.</returns>
	private async Task<bool> OpenAsync(bool asked, CancellationToken cancellationToken)
	{
		if (IsSaving || picker.IsActive)
		{
			return false;
		}

		var mine = ++generation;
		ParkedCar? saved;
		try
		{
			saved = await settings.GetCarAsync().ConfigureAwait(false);
		}
		catch (SavedDataUnreadableException)
		{
			// Not the same as "no car": the car may well be saved, so the driver is not told that it is gone.
			Say(asked && mine == generation, CarTabTexts.SpaceChoiceLoadFailed);
			return false;
		}

		if (mine != generation || IsSaving)
		{
			return false;
		}

		if (IsActive && saved?.Time == chosenFor?.Time)
		{
			return true;
		}

		Dismiss();
		if (saved is null)
		{
			Say(asked, CarTabTexts.SpaceChoiceCarGone);
			return false;
		}

		if (saved.IsInCarPark)
		{
			Say(asked, CarTabTexts.SpaceChoiceInCarPark);
			return false;
		}

		return await OpenForAsync(saved, asked, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Loads the spaces around a car and opens the choice when there is at least one.
	/// </summary>
	/// <param name="saved">The saved car.</param>
	/// <param name="asked">Whether the driver asked, so that a failure is said.</param>
	/// <param name="cancellationToken">Cancels the loading.</param>
	/// <returns>A task with <see langword="true"/> when the choice opened.</returns>
	private async Task<bool> OpenForAsync(ParkedCar saved, bool asked, CancellationToken cancellationToken)
	{
		var mine = ++generation;
		chosenFor = saved;
		carSeen = car.Car?.Time == saved.Time;
		try
		{
			var found = await sender.Send(new FindNearbySpacesQuery(saved.Point.Latitude, saved.Point.Longitude), cancellationToken).ConfigureAwait(false);
			if (mine != generation || picker.IsActive)
			{
				return false;
			}

			if (found.IsFailure || found.Value.Count == 0)
			{
				Say(asked, found.IsFailure ? CarTabTexts.SpaceChoiceLoadFailed : CarTabTexts.SpaceChoiceNoSpaces);
				return false;
			}

			Spaces = [.. found.Value.Select(space => space.Point)];
			Selected = Spaces[0];
			IsActive = true;

			// Following the position would pan the map away from the spaces.
			spot.SuspendFollowing();
			NotifyChanged();
			return true;
		}
		finally
		{
			// A load that opened nothing must not make a later change of the car drop a newer load.
			if (mine == generation && !IsActive)
			{
				chosenFor = null;
			}
		}
	}

	/// <summary>
	/// Shows a message when it is wanted.
	/// </summary>
	/// <param name="wanted">Whether the message is shown.</param>
	/// <param name="message">The message.</param>
	private void Say(bool wanted, string message)
	{
		if (wanted)
		{
			toast.Show(message);
		}
	}

	/// <summary>
	/// Closes the choice, also while it saves, and drops the answer of a load that is on its way.
	/// </summary>
	private void Dismiss()
	{
		generation++;
		chosenFor = null;
		if (!IsActive)
		{
			return;
		}

		IsActive = false;
		Selected = null;
		Spaces = [];
		spot.ResumeFollowing();
		NotifyChanged();
	}

	/// <summary>
	/// Closes the choice, or drops the spaces being loaded, when the car they are for was cleared, replaced by a new parking or put in a car park.
	/// </summary>
	/// <param name="sender">The car view model.</param>
	/// <param name="e">Not used.</param>
	private void OnCarChanged(object? sender, EventArgs e)
	{
		if (chosenFor is null)
		{
			return;
		}

		if (car.Car is { IsInCarPark: false } current && current.Time == chosenFor.Time)
		{
			carSeen = true;
		}
		else if (carSeen)
		{
			Dismiss();
		}
	}

	/// <summary>
	/// Closes the choice when the account the phone showed must be forgotten.
	/// </summary>
	/// <param name="sender">The notice.</param>
	/// <param name="e">Not used.</param>
	private void OnDataReset(object? sender, EventArgs e) => Dismiss();
	#endregion
}
