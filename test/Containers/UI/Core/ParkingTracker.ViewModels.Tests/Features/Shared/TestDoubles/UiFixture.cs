using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.SavedPlaces.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Queries.DecideSpot;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindFreeSpots;
using ParkingTracker.Application.Features.SpotDecisions.Queries.FindNearbySpaces;
using ParkingTracker.Application.Features.Vehicles.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.Domain.Features.ParkingDetection.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Tolerances;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.Car;
using ParkingTracker.ViewModels.Features.CarSharing;
using ParkingTracker.ViewModels.Features.Card;
using ParkingTracker.ViewModels.Features.FirstRun;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Payment;
using ParkingTracker.ViewModels.Features.Places;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Navigation;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Search;
using ParkingTracker.ViewModels.Features.Vehicles;
using Pivot.Framework.Application.Abstractions.Messaging;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Builds every view model over substitutes for the ports and a fake clock, so that a test changes only the answer it is
///              about. The ports answer with calm defaults: online, nothing saved, nothing allowed or denied yet.
/// </summary>
internal sealed class UiFixture : IDisposable
{
	#region Static Instances
	/// <summary>
	/// The moment every test starts at: Tuesday 17 November 2026, 10:00, in the UTC time zone.
	/// </summary>
	public static readonly DateTimeOffset Start = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);

	/// <summary>
	/// A place in the Louise area of Brussels.
	/// </summary>
	public static readonly GeoPoint Here = new(50.8250, 4.3606);
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="UiFixture"/> class with every view model built.
	/// </summary>
	/// <param name="configureSettings">Sets up the settings store before any view model reads it, for example a saved car; <see langword="null"/> keeps the calm defaults.</param>
	public UiFixture(Action<ISettingsStore>? configureSettings = null)
	{
		Clock = new FakeTimeProvider(Start);
		Network.IsOnline.Returns(true);
		Permissions.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new LocationPermissionStatus(PermissionState.Unknown, PermissionState.Unknown));
		Settings.GetLayersAsync().Returns(new LayerSettings());
		Settings.GetAlertsEnabledAsync().Returns(true);
		configureSettings?.Invoke(Settings);
		ReferenceData.GetReferenceDataAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Data()));
		Toast = new ToastViewModel(Clock);
		Permission = new LocationPermissionViewModel(Permissions, Settings, Clock, Toast);
		Card = new CardViewModel(Sender, Settings, ReferenceData, Launcher, Clock, Planner, CardReminders, Notifier, Widget);
		FirstRun = new FirstRunViewModel(Settings, Permission, Card, BackNavigation);
		Nearest = new NearestSpotViewModel(Sender, Launcher, Clock);
		Spot = new SpotCheckViewModel(Sender, Tracker, Clock, Toast, Nearest, Card);
		Search = new SearchViewModel(Sender, Spot, Toast, Clock);
		Notifier.RequestPermissionAsync(Arg.Any<CancellationToken>()).Returns(true);
		Notifier.AreAllowedAsync(Arg.Any<CancellationToken>()).Returns(true);
		Notifier.ArePaidHoursAlertsAllowedAsync(Arg.Any<CancellationToken>()).Returns(true);
		ActivityPermissions.IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(true);
		Alarms.ScheduleAsync(Arg.Any<IReadOnlyList<ReminderAlarm>>(), Arg.Any<CancellationToken>()).Returns(AlarmPrecision.Exact);
		OccupiedSpaceConsent.WithdrawAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		AnswerChecks(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.OffStreet)));
		Shares.RefreshAsync(Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
		Decider = new CarDecider(Sender, Shares, ShareClient, Substitute.For<IClientConfigProvider>(), Settings, Clock);
		Sharing = new CarShareRoleChange(Shares, Alarms, Planner, new TimerRestorer(Settings, Alarms, Clock), Widget, NullLogger<CarShareRoleChange>.Instance);
		Car = new CarViewModel(Settings, Launcher, Spot, Toast, Clock, Alarms, Notifier, AlertCoordinator, ActivityPermissions, Flusher, Availability, OccupiedSpaceConsent, Planner, CardReminders, Widget, new TimerRestorer(Settings, Alarms, Clock), Sharing, Decider);
		Details = new SpotDetailsViewModel(Spot);
		TimerOffer = new TimerOfferViewModel(Car, Details);
		Layers = new MapLayersViewModel(Sender, Settings, Network, Launcher, Clock);
		PlacesStore.GetPlacesAsync(Arg.Any<CancellationToken>()).Returns([]);
		VehicleStore.GetAsync(Arg.Any<CancellationToken>()).Returns((VehicleDetails?)null);
		Places = new PlacesViewModel(PlacesStore, Spot, Toast);
		VehicleModels.GetModelsAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<VehicleModelOption>>([]));
		Vehicle = new VehicleViewModel(VehicleStore, ReferenceData, VehicleModels, Toast, Clock);
		Reset = new AccountDataReset(ResetNotice, Places, Vehicle, Card, Car, Alarms, NullLogger<AccountDataReset>.Instance, Planner, CardReminders);
		AnswerSpaces();
		Picker = new PlacePickerViewModel(PlacesStore, Sender, Spot, Places, Toast, Clock);
		SpaceChoice = new SpaceChoiceViewModel(Settings, Sender, Car, Picker, Spot, Toast, ResetNotice);
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the substitute for the side of the shared car; by default sharing is not possible.
	/// </summary>
	public ICarShareStore Shares { get; } = Substitute.For<ICarShareStore>();

	/// <summary>
	/// Gets the substitute for the server side of a shared car.
	/// </summary>
	public ICarShareClient ShareClient { get; } = Substitute.For<ICarShareClient>();

	/// <summary>
	/// Gets the decider of the parked car, over <see cref="Sender"/>, <see cref="Shares"/> and <see cref="ShareClient"/>.
	/// </summary>
	public ICarDecider Decider { get; }

	/// <summary>
	/// Gets the fake clock every view model reads; a test moves it with <c>Advance</c>.
	/// </summary>
	public FakeTimeProvider Clock { get; }

	/// <summary>
	/// Gets the substitute for the sender of spot availability events, whose calls a test can read.
	/// </summary>
	public IAvailabilitySender Availability { get; } = Substitute.For<IAvailabilitySender>();

	/// <summary>
	/// Gets the substitute for the consent to show the exact space, whose withdrawal succeeds.
	/// </summary>
	public IOccupiedSpaceConsent OccupiedSpaceConsent { get; } = Substitute.For<IOccupiedSpaceConsent>();

	/// <summary>
	/// Gets the substitute for the mediator that carries every query; a test sets the answer of a query on it.
	/// </summary>
	public ISender Sender { get; } = Substitute.For<ISender>();

	/// <summary>
	/// Gets the substitute for the position source of the device; <see cref="RaiseFix"/> and <see cref="RaiseLocationError"/> raise its events.
	/// </summary>
	public ILocationTracker Tracker { get; } = Substitute.For<ILocationTracker>();

	/// <summary>
	/// Gets the substitute for the location permissions of the device, which answers "unknown" until a test says otherwise.
	/// </summary>
	public ILocationPermissions Permissions { get; } = Substitute.For<ILocationPermissions>();

	/// <summary>
	/// Gets the substitute for the saved settings: the card, the car, the layer switches and the welcome flag. It saves nothing and answers "nothing saved".
	/// </summary>
	public ISettingsStore Settings { get; } = Substitute.For<ISettingsStore>();

	/// <summary>
	/// Gets the substitute for the opener of web, phone and navigation links; a test checks which address was opened.
	/// </summary>
	public ILinkLauncher Launcher { get; } = Substitute.For<ILinkLauncher>();

	/// <summary>
	/// Gets the substitute for the reference data (municipalities and sectors) that the card dialog lists; it answers a small fixed set.
	/// </summary>
	public IReferenceData ReferenceData { get; } = Substitute.For<IReferenceData>();

	/// <summary>
	/// Gets the substitute for the connection status; it says the device is online.
	/// </summary>
	public INetworkStatus Network { get; } = Substitute.For<INetworkStatus>();

	/// <summary>
	/// Gets the real toast that shows the short messages of the screens; a test reads its <c>Message</c>.
	/// </summary>
	public ToastViewModel Toast { get; }

	/// <summary>
	/// Gets the real view model of the location permission flow, over the permissions and settings substitutes.
	/// </summary>
	public LocationPermissionViewModel Permission { get; }

	/// <summary>
	/// Gets the real view model of the first-run flow, over the back stack of <see cref="BackNavigation"/>.
	/// </summary>
	public FirstRunViewModel FirstRun { get; }

	/// <summary>
	/// Gets the real stack of things the back button closes.
	/// </summary>
	public BackNavigation BackNavigation { get; } = new();

	/// <summary>
	/// Gets the real view model of the parking card dialog and the card line.
	/// </summary>
	public CardViewModel Card { get; }

	/// <summary>
	/// Gets the real view model of the nearest free spot block of the bottom sheet.
	/// </summary>
	public NearestSpotViewModel Nearest { get; }

	/// <summary>
	/// Gets the real view model of the main screen, which follows the position or the pin and checks the spot.
	/// </summary>
	public SpotCheckViewModel Spot { get; }

	/// <summary>
	/// Gets the real view model of the address search bar, which shows its result through <see cref="Spot"/>.
	/// </summary>
	public SearchViewModel Search { get; }

	/// <summary>
	/// Gets the real view model of the "My car" dialog, which saves the place of the parked car.
	/// </summary>
	public CarViewModel Car { get; }

	/// <summary>
	/// Gets the real view model of the spot details sheet, over <see cref="Spot"/>.
	/// </summary>
	public SpotDetailsViewModel Details { get; }

	/// <summary>
	/// Gets the real view model of the offer of the timer after a payment, over <see cref="Car"/> and <see cref="Details"/>.
	/// </summary>
	public TimerOfferViewModel TimerOffer { get; }

	/// <summary>
	/// Gets the substitute for the alarms that show the timer reminders; it schedules exact alarms.
	/// </summary>
	public IAlarmScheduler Alarms { get; } = Substitute.For<IAlarmScheduler>();

	/// <summary>
	/// Gets the substitute for the planner of the alerts before the paid hours; it holds no plan.
	/// </summary>
	public IMoveCarAlertPlanner Planner { get; } = Substitute.For<IMoveCarAlertPlanner>();

	/// <summary>
	/// Gets the substitute for the planner of the card expiry reminders.
	/// </summary>
	public ICardExpiryReminderPlanner CardReminders { get; } = Substitute.For<ICardExpiryReminderPlanner>();

	/// <summary>
	/// Gets the substitute of the updater of the home screen widget.
	/// </summary>
	public ICarWidgetUpdater Widget { get; } = Substitute.For<ICarWidgetUpdater>();

	/// <summary>
	/// Gets the substitute for the background service of the parking alerts; it is not running.
	/// </summary>
	public IParkingWatchService WatchService { get; } = Substitute.For<IParkingWatchService>();

	/// <summary>
	/// Gets the substitute for the notifications; it allows them.
	/// </summary>
	public INotifier Notifier { get; } = Substitute.For<INotifier>();

	/// <summary>
	/// Gets the substitute for the physical activity permission; it is granted.
	/// </summary>
	public IActivityRecognitionPermissions ActivityPermissions { get; } = Substitute.For<IActivityRecognitionPermissions>();

	/// <summary>
	/// Gets the shared car, not shared unless a test says so.
	/// </summary>
	public CarShareRoleChange Sharing { get; }

	/// <summary>
	/// Gets the scripted writer of the pending change of the parked car.
	/// </summary>
	public IPendingWriteFlusher Flusher { get; } = Substitute.For<IPendingWriteFlusher>();

	/// <summary>
	/// Gets the scripted primer of the reference data.
	/// </summary>
	public IReferenceDataPrimer Primer { get; } = Substitute.For<IReferenceDataPrimer>();

	/// <summary>
	/// Gets the substitute for the coordinator of the background service.
	/// </summary>
	public IParkingAlertCoordinator AlertCoordinator { get; } = Substitute.For<IParkingAlertCoordinator>();

	/// <summary>
	/// Gets the real view model of the map layers, over the mediator, settings and network substitutes.
	/// </summary>
	public MapLayersViewModel Layers { get; }

	/// <summary>
	/// Gets the substitute for the saved places store, which holds no place.
	/// </summary>
	public IPlacesStore PlacesStore { get; } = Substitute.For<IPlacesStore>();

	/// <summary>
	/// Gets the substitute for the vehicle store, which holds no vehicle.
	/// </summary>
	public IVehicleStore VehicleStore { get; } = Substitute.For<IVehicleStore>();

	/// <summary>
	/// Gets the port to the car models of a make, which suggests none until a test says otherwise.
	/// </summary>
	public IVehicleModels VehicleModels { get; } = Substitute.For<IVehicleModels>();

	/// <summary>
	/// Gets the real view model of the saved places, over <see cref="PlacesStore"/>.
	/// </summary>
	public PlacesViewModel Places { get; }

	/// <summary>
	/// Gets the real view model of the vehicle profile, over <see cref="VehicleStore"/>.
	/// </summary>
	public VehicleViewModel Vehicle { get; }

	/// <summary>
	/// Gets the real view model of the map picker of Home and Work.
	/// </summary>
	public PlacePickerViewModel Picker { get; }

	/// <summary>
	/// Gets the real view model of the choice of the parking space.
	/// </summary>
	public SpaceChoiceViewModel SpaceChoice { get; }

	/// <summary>
	/// Gets the substitute for the store of the session tokens.
	/// </summary>
	public ISessionTokenStore Tokens { get; } = Substitute.For<ISessionTokenStore>();

	/// <summary>
	/// Gets the notice that tells the stores to forget the account.
	/// </summary>
	public AccountDataResetNotice ResetNotice { get; } = new();

	/// <summary>
	/// Gets the real reset of the account data on the screens, over the view models above.
	/// </summary>
	public AccountDataReset Reset { get; }

	/// <summary>
	/// Gets the substitute for the language rule, which settles nothing; a test reads its calls.
	/// </summary>
	public ILanguageSync LanguageSync { get; } = Substitute.For<ILanguageSync>();
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the account view model over the given client and Google sign-in, with the reset of this fixture.
	/// </summary>
	/// <param name="client">The session client.</param>
	/// <param name="google">Tells whether this build can sign in with Google.</param>
	/// <returns>The account view model.</returns>
	public AccountViewModel CreateAccount(ISessionClient client, IGoogleSignIn google) => new(client, google, Toast, Reset, LanguageSync);

	/// <summary>
	/// Makes every spot check answer with a decision.
	/// </summary>
	/// <param name="decision">The decision to answer with.</param>
	public void AnswerChecks(SpotDecision decision)
	{
		Sender.Send(Arg.Any<DecideSpotQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success(decision));
	}

	/// <summary>
	/// Makes every nearest-spot search answer with spots.
	/// </summary>
	/// <param name="spots">The spots to answer with, nearest first.</param>
	public void AnswerSearches(params FreeSpot[] spots)
	{
		Sender.Send(Arg.Any<FindFreeSpotsQuery>(), Arg.Any<CancellationToken>()).Returns(Result.Success<IReadOnlyList<FreeSpot>>(spots));
	}

	/// <summary>
	/// Makes the search for parking spaces near the car answer with these.
	/// </summary>
	/// <param name="spaces">The places of the spaces, nearest first.</param>
	public void AnswerSpaces(params GeoPoint[] spaces)
	{
		Sender.Send(Arg.Any<FindNearbySpacesQuery>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success<IReadOnlyList<ReservedSpace>>([.. spaces.Select(space => new ReservedSpace(space, 0))]));
	}

	/// <summary>
	/// Raises a fix on the tracker substitute.
	/// </summary>
	/// <param name="fix">The fix to deliver.</param>
	public void RaiseFix(GpsFix fix)
	{
		Tracker.FixReceived += Raise.EventWith(Tracker, new LocationFixEventArgs(fix));
	}

	/// <summary>
	/// Raises a location failure on the tracker substitute.
	/// </summary>
	/// <param name="message">What went wrong.</param>
	/// <param name="kind">Whether the tracker stopped or only has no position for now.</param>
	public void RaiseLocationError(string message, LocationErrorKind kind = LocationErrorKind.Stopped)
	{
		Tracker.ErrorOccurred += Raise.EventWith(Tracker, new LocationErrorEventArgs(message, kind));
	}

	/// <summary>
	/// Builds a fix at the current moment of the fake clock.
	/// </summary>
	/// <param name="point">Where the fix is; <see cref="Here"/> when omitted.</param>
	/// <param name="accuracy">The accuracy in metres.</param>
	/// <returns>The fix.</returns>
	public GpsFix FixNow(GeoPoint? point = null, double accuracy = 10) => new(point ?? Here, accuracy, null, Clock.GetUtcNow());

	/// <summary>
	/// Builds a decision for a spot that is in a zone, so that the nearest-spot search follows a paid answer.
	/// </summary>
	/// <param name="verdict">The verdict of the decision.</param>
	/// <returns>The decision.</returns>
	public static SpotDecision InZone(Verdict verdict)
	{
		var surface = new ZoneSurface("1", "Avenue Louise", "Louizalaan", "IXELLES", 1, null, new SurfaceShape([]));
		return SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable), new ZoneReading(surface, null, null));
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		SpaceChoice.Dispose();
		Picker.Dispose();
		Car.Dispose();
		Spot.Dispose();
		Layers.Dispose();
		Toast.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the reference data: the City of Brussels with one sector, a municipality with areas and one without.
	/// </summary>
	/// <returns>The reference data.</returns>
	private static ReferenceDataSet Data()
	{
		var city = new Municipality("bruxelles", "Bruxelles (Ville)", "Brussel (Stad)", "BRUXELLES", MunicipalityKind.Streets, [], [], null);
		var ixelles = new Municipality("ixelles", "Ixelles", "Elsene", "IXELLES", MunicipalityKind.Mailles, ["IXLR"], ["LIM_X"], null);
		var etterbeek = new Municipality("etterbeek", "Etterbeek", "Etterbeek", "ETTERBEEK", MunicipalityKind.Whole, [], [], "Etterbeek");
		var louise = new SectorDefinition("louise", "Louise", "Louiza", null, null, [], [], []);
		var tolerances = louise with { Tolerances = [new ToleranceAgreement("IXL_LOUISE", "Ixelles - Louise", "ixelles", [])] };
		return new ReferenceDataSet([city, ixelles, etterbeek], [louise], [tolerances], [new VehicleMakeEntry("renault", "Renault", []), new VehicleMakeEntry("tesla", "Tesla", [])]);
	}
	#endregion
}
