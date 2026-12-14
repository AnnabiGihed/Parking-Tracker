using Microsoft.AspNetCore.Components;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Domain.Features.SavedPlaces.ValueObjects;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shell;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.Shared.Features.Places.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The Places tab (ui-design.md section 5.4): Home, Work and the favourites as rows. A tap on a saved place returns to Here
///              and shows the place on the map; a tap on Home or Work that is not set ("Set home", "Set work") returns to Here and
///              starts the map picker, as does "Add a place" for a favourite. Each saved place has an edit action that opens the
///              picker on it. The picker lives on the Here tab, because it draws on the map. When the tab opens, each saved place gets a
///              verdict chip (free, free nearby, no free spot, pay, check, retry) from the <see cref="PlaceVerdictsViewModel"/>, with a spinner
///              chip until its answer comes. A place saved on a building shows the nearest free spot for the card under the row, or that
///              there is none; a place with no answer shows its reason, and its chip is a "Retry" button that decides it again.
/// </summary>
public sealed partial class PlacesView : ViewModelComponent<PlacesViewModel>
{
	#region Fields
	/// <summary>
	/// Cancels the decisions of the places when the tab is left.
	/// </summary>
	private readonly CancellationTokenSource lifetime = new();
	#endregion

	#region Injected Services
	/// <summary>
	/// Gets or sets the favourites, which add and change favourite places.
	/// </summary>
	[Inject]
	public FavouritesViewModel Favourites { get; set; } = null!;

	/// <summary>
	/// Gets or sets the map picker that a place that is not set, or the edit action, opens.
	/// </summary>
	[Inject]
	public PlacePickerViewModel Picker { get; set; } = null!;

	/// <summary>
	/// Gets or sets the tab shell, which every action returns to Here because the map is there.
	/// </summary>
	[Inject]
	public ShellViewModel Tabs { get; set; } = null!;

	/// <summary>
	/// Gets or sets the live verdicts of the saved places, which the chips on the rows show.
	/// </summary>
	[Inject]
	public PlaceVerdictsViewModel Verdicts { get; set; } = null!;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the tooltip and accessible name of the edit button of the Home row.
	/// </summary>
	private static string EditHomeLabel => EditLabelOf(PlacesTexts.PlaceNameHome);

	/// <summary>
	/// Gets the tooltip and accessible name of the edit button of the Work row.
	/// </summary>
	private static string EditWorkLabel => EditLabelOf(PlacesTexts.PlaceNameWork);
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override void OnInitialized()
	{
		base.OnInitialized();
		Verdicts.Changed += OnVerdictsChanged;
	}

	/// <inheritdoc />
	protected override Task OnInitializedAsync() => Verdicts.RefreshAsync(ViewModel.Saved, lifetime.Token);
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			Verdicts.Changed -= OnVerdictsChanged;
			lifetime.Cancel();
			lifetime.Dispose();
		}

		base.Dispose(disposing);
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles a tap on the Home row.
	/// </summary>
	/// <returns>A task that completes when the place was shown.</returns>
	private Task OnGoHomeAsync() => GoAsync(PlaceKind.Home);

	/// <summary>
	/// Handles a tap on the Work row.
	/// </summary>
	/// <returns>A task that completes when the place was shown.</returns>
	private Task OnGoWorkAsync() => GoAsync(PlaceKind.Work);

	/// <summary>
	/// Handles the edit button of the Home row.
	/// </summary>
	private void OnEditHome() => StartPicker(PlaceKind.Home);

	/// <summary>
	/// Handles the edit button of the Work row.
	/// </summary>
	private void OnEditWork() => StartPicker(PlaceKind.Work);

	/// <summary>
	/// Handles a tap on the row of a favourite.
	/// </summary>
	/// <param name="favourite">The favourite.</param>
	/// <returns>A task that completes when the place was shown.</returns>
	private Task OnShowAsync(PlaceShortcut favourite)
	{
		Tabs.Select(AppTab.Here);
		return Favourites.ShowAsync(favourite);
	}

	/// <summary>
	/// Handles the edit button of a favourite.
	/// </summary>
	/// <param name="favourite">The favourite.</param>
	private void OnEdit(PlaceShortcut favourite)
	{
		Tabs.Select(AppTab.Here);
		Favourites.Edit(favourite);
	}

	/// <summary>
	/// Handles "Add a place".
	/// </summary>
	private void OnAdd()
	{
		Tabs.Select(AppTab.Here);
		Favourites.Add();
	}

	/// <summary>
	/// Renders the rows again when a verdict arrived. The event comes from the thread of a decision.
	/// </summary>
	/// <param name="sender">The verdicts view model.</param>
	/// <param name="e">Not used.</param>
	private void OnVerdictsChanged(object? sender, EventArgs e) => _ = InvokeAsync(StateHasChanged);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gets the tooltip and accessible name of the edit button of a place.
	/// </summary>
	/// <param name="name">The name of the place.</param>
	/// <returns>For example <c>Edit Home</c>.</returns>
	private static string EditLabelOf(string name) => ResourceText.Format(PlacesTexts.EditPlace, name);

	/// <summary>
	/// Gets the line under a place: the nearby free spot, that none was found, or why the place has no answer.
	/// </summary>
	/// <param name="place">The saved place, or <see langword="null"/> when it is not set.</param>
	/// <returns>The reason, or <see langword="null"/> when the place is not set or has an answer.</returns>
	private string? NoteOf(PlaceShortcut? place) => place is null ? null : Verdicts.VerdictOf(place)?.Reason;

	/// <summary>
	/// Gets the tone of the line under a place, the tone of its chip, so that a nearby free spot reads green and only a place
	/// without an answer reads as a warning.
	/// </summary>
	/// <param name="place">The saved place, or <see langword="null"/> when it is not set.</param>
	/// <returns>The tone, or <see langword="null"/> when the place is not set or not decided yet.</returns>
	private string? NoteToneOf(PlaceShortcut? place) => place is null ? null : Verdicts.VerdictOf(place)?.Tone;

	/// <summary>
	/// Shows a saved place on the map, or starts the picker when the place is not set.
	/// </summary>
	/// <param name="kind">Home or work.</param>
	/// <returns>A task that completes when the place was shown.</returns>
	private Task GoAsync(PlaceKind kind)
	{
		Tabs.Select(AppTab.Here);
		if (ViewModel.PlaceOf(kind) is null)
		{
			Picker.Start(kind);
			return Task.CompletedTask;
		}

		return ViewModel.ShowAsync(kind);
	}

	/// <summary>
	/// Returns to Here and starts the picker on a kind of place, which shows the saved place with its pin.
	/// </summary>
	/// <param name="kind">Home or work.</param>
	private void StartPicker(PlaceKind kind)
	{
		Tabs.Select(AppTab.Here);
		Picker.Start(kind);
	}
	#endregion
}
