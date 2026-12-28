using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;

namespace ParkingTracker.Infrastructure.PublishedDecisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The settings of the engine on the server, in the API and in the shadow comparison: one fixed card, or none, and nothing
///              else. The engine only reads the card; the saving members are refused, because the server's engine never changes a setting.
/// </summary>
public sealed class FixedCardSettingsStore : ISettingsStore
{
	#region Fields
	/// <summary>
	/// The card, or <see langword="null"/>.
	/// </summary>
	private readonly ParkingCard? card;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="FixedCardSettingsStore"/> class.
	/// </summary>
	/// <param name="card">The card the engine reads, or <see langword="null"/> for a driver without one.</param>
	public FixedCardSettingsStore(ParkingCard? card)
	{
		this.card = card;
	}
	#endregion

	#region ISettingsStore Implementation
	/// <inheritdoc />
	public Task<ParkingCard?> GetCardAsync() => Task.FromResult(card);

	/// <inheritdoc />
	public Task SaveCardAsync(ParkingCard card) => throw ReadOnly();

	/// <inheritdoc />
	public Task ClearCardAsync() => throw ReadOnly();

	/// <inheritdoc />
	public Task<ParkedCar?> GetCarAsync() => Task.FromResult<ParkedCar?>(null);

	/// <inheritdoc />
	public Task<CarSaveOutcome> SaveCarAsync(ParkedCar car) => throw ReadOnly();

	/// <inheritdoc />
	public Task<SavedParking> GetParkingAsync() => Task.FromResult(default(SavedParking));

	/// <inheritdoc />
	public Task<DateTimeOffset?> GetSavedCarTimeAsync() => Task.FromResult<DateTimeOffset?>(null);

	/// <inheritdoc />
	public Task<CarLeaveOutcome> LeaveCarAsync(ParkedCar expected) => throw ReadOnly();

	/// <inheritdoc />
	public Task<ParkingTimer?> GetTimerAsync() => Task.FromResult<ParkingTimer?>(null);

	/// <inheritdoc />
	public Task<CarSaveOutcome> SaveTimerAsync(ParkingTimer timer) => throw ReadOnly();

	/// <inheritdoc />
	public Task<CarSaveOutcome> ClearTimerAsync() => throw ReadOnly();

	/// <inheritdoc />
	public Task<bool> GetAlertsEnabledAsync() => Task.FromResult(false);

	/// <inheritdoc />
	public Task SaveAlertsEnabledAsync(bool enabled) => throw ReadOnly();

	/// <inheritdoc />
	public Task<LayerSettings> GetLayersAsync() => Task.FromResult(new LayerSettings());

	/// <inheritdoc />
	public Task SaveLayersAsync(LayerSettings layers) => throw ReadOnly();

	/// <inheritdoc />
	public Task<bool> GetWelcomeSeenAsync() => Task.FromResult(true);

	/// <inheritdoc />
	public Task SaveWelcomeSeenAsync() => throw ReadOnly();

	/// <inheritdoc />
	public Task<AppearanceMode> GetAppearanceAsync() => Task.FromResult(AppearanceMode.FollowPhone);

	/// <inheritdoc />
	public Task SaveAppearanceAsync(AppearanceMode mode) => throw ReadOnly();

	/// <inheritdoc />
	public Task<NavigationApp> GetNavigationAppAsync() => Task.FromResult(NavigationApp.Waze);

	/// <inheritdoc />
	public Task SaveNavigationAppAsync(NavigationApp app) => throw ReadOnly();

	/// <inheritdoc />
	public Task<DateTimeOffset?> GetPermissionSnoozeUntilAsync() => Task.FromResult<DateTimeOffset?>(null);

	/// <inheritdoc />
	public Task SavePermissionSnoozeUntilAsync(DateTimeOffset until) => throw ReadOnly();
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes the exception of a member that would change a setting.
	/// </summary>
	/// <returns>The exception.</returns>
	private static NotSupportedException ReadOnly() => new("The settings of the engine on the server are fixed."); // not-user-text: diagnostic of the comparison tool, never shown to a driver
	#endregion
}
