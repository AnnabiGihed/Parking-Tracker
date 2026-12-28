using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.Domain.Features.Cards.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;

namespace ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : A settings store that holds one card and nothing else, for tests that only need the card the decisions read.
/// </summary>
public sealed class StaticSettingsStore : ISettingsStore
{
	#region Fields
	/// <summary>
	/// The card the store returns.
	/// </summary>
	private readonly ParkingCard? card;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StaticSettingsStore"/> class.
	/// </summary>
	/// <param name="card">The saved card, or <see langword="null"/> for none.</param>
	public StaticSettingsStore(ParkingCard? card)
	{
		this.card = card;
	}
	#endregion

	#region ISettingsStore Implementation
	/// <inheritdoc />
	public Task<ParkingCard?> GetCardAsync() => Task.FromResult(card);

	/// <inheritdoc />
	public Task SaveCardAsync(ParkingCard card) => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task ClearCardAsync() => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<ParkedCar?> GetCarAsync() => Task.FromResult<ParkedCar?>(null);

	/// <inheritdoc />
	public Task<CarSaveOutcome> SaveCarAsync(ParkedCar car) => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<SavedParking> GetParkingAsync() => Task.FromResult(default(SavedParking));

	/// <inheritdoc />
	public Task<DateTimeOffset?> GetSavedCarTimeAsync() => Task.FromResult<DateTimeOffset?>(null);

	/// <inheritdoc />
	public Task<CarLeaveOutcome> LeaveCarAsync(ParkedCar expected) => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<ParkingTimer?> GetTimerAsync() => Task.FromResult<ParkingTimer?>(null);

	/// <inheritdoc />
	public Task<CarSaveOutcome> SaveTimerAsync(ParkingTimer timer) => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<CarSaveOutcome> ClearTimerAsync() => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<bool> GetAlertsEnabledAsync() => Task.FromResult(true);

	/// <inheritdoc />
	public Task SaveAlertsEnabledAsync(bool enabled) => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<LayerSettings> GetLayersAsync() => Task.FromResult(new LayerSettings());

	/// <inheritdoc />
	public Task SaveLayersAsync(LayerSettings layers) => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<bool> GetWelcomeSeenAsync() => Task.FromResult(true);

	/// <inheritdoc />
	public Task SaveWelcomeSeenAsync() => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<AppearanceMode> GetAppearanceAsync() => Task.FromResult(AppearanceMode.FollowPhone);

	/// <inheritdoc />
	public Task SaveAppearanceAsync(AppearanceMode mode) => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<NavigationApp> GetNavigationAppAsync() => Task.FromResult(NavigationApp.Waze);

	/// <inheritdoc />
	public Task SaveNavigationAppAsync(NavigationApp app) => throw new NotSupportedException("This store is read-only.");

	/// <inheritdoc />
	public Task<DateTimeOffset?> GetPermissionSnoozeUntilAsync() => Task.FromResult<DateTimeOffset?>(null);

	/// <inheritdoc />
	public Task SavePermissionSnoozeUntilAsync(DateTimeOffset until) => throw new NotSupportedException("This store is read-only.");
	#endregion
}
