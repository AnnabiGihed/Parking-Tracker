using System.Globalization;
using System.Text;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Application.Features.CarParks.Texts;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Services;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.Cars.ValueObjects;
using ParkingTracker.Domain.Features.Cars.ValueObjects.MoveCar;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.CarSharing;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.Shared.Navigation;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.Car;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The Car tab and its badge: saves where the user parked from the position or the pin that is on screen, shows it on the
///              map, opens Google Maps with walking directions back to it, and forgets it (with an "Undo" for 8 seconds). It also holds the
///              parking alerts switch (which starts and stops the background service) and the parking timer (presets, a stepper of 15
///              minutes, start, stop, +30 minutes while a timer runs), with the texts of the ring, the reminder line, the timer sheet and
///              the badge of the tab, which turn warn 15 minutes before the end. The texts refresh every 30 seconds. It also keeps the
///              alerts before the paid hours in step with what the driver does with the car and says when they come (ADR-0056), and asks for
///              the home screen widget to be drawn again when the car or the timer changed (ADR-0057). The sheet
///              that sets the timer is drawn by a <c>DialogBridge</c> through <see cref="IDialogViewModel"/>, so this class never references Radzen.
/// </summary>
public sealed class CarViewModel : ViewModelBase, IDialogViewModel, IDisposable
{
	#region Constants
	/// <summary>
	/// The length the timer form starts with, in minutes.
	/// </summary>
	public const int DefaultMinutes = 120;

	/// <summary>
	/// The minutes the "+30 min" button adds.
	/// </summary>
	public const int ExtensionMinutes = 30;

	/// <summary>
	/// The step of the length stepper of the timer sheet, in minutes.
	/// </summary>
	public const int StepMinutes = 15;

	/// <summary>
	/// The shortest length the stepper allows, in minutes.
	/// </summary>
	public const int MinMinutes = 15;

	/// <summary>
	/// The longest length the stepper allows, in minutes (24 hours).
	/// </summary>
	public const int MaxMinutes = 1440;
	#endregion

	#region Static Instances
	/// <summary>
	/// The preset lengths of the timer in minutes: 30 minutes, 1, 2 and 3 hours.
	/// </summary>
	public static readonly IReadOnlyList<int> Presets = [30, 60, 120, 180];

	/// <summary>
	/// How long the "Undo" of a cleared car stays on screen.
	/// </summary>
	public static readonly TimeSpan UndoDuration = TimeSpan.FromSeconds(8);

	/// <summary>
	/// How often the time left is written again.
	/// </summary>
	private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(30);

	/// <summary>
	/// The time left under which the ring and the badge warn.
	/// </summary>
	private static readonly TimeSpan WarnBelow = TimeSpan.FromMinutes(15);
	#endregion

	#region Fields
	/// <summary>
	/// Port to the saved car.
	/// </summary>
	private readonly ISettingsStore settings;

	/// <summary>
	/// Opens the walking directions.
	/// </summary>
	private readonly ILinkLauncher launcher;

	/// <summary>
	/// The screen that knows where the user is and what the app said.
	/// </summary>
	private readonly SpotCheckViewModel spot;

	/// <summary>
	/// Shows the messages of the Car tab.
	/// </summary>
	private readonly ToastViewModel toast;

	/// <summary>
	/// Clock that stamps the saved position.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Schedules and cancels the reminders of the timer.
	/// </summary>
	private readonly IAlarmScheduler alarms;

	/// <summary>
	/// Asks for the permission to show notifications.
	/// </summary>
	private readonly INotifier notifier;

	/// <summary>
	/// Starts and stops the background service that follows the alerts switch.
	/// </summary>
	private readonly IParkingAlertCoordinator alertCoordinator;

	/// <summary>
	/// Asks for the permission to read the physical activity, which lets the alerts keep the GPS off until a car trip starts.
	/// </summary>
	private readonly IActivityRecognitionPermissions activity;

	/// <summary>
	/// Writes the time left again every 30 seconds.
	/// </summary>
	private readonly ITimer refreshTimer;

	/// <summary>
	/// Writes the pending change of the parked car when the network returns.
	/// </summary>
	private readonly IPendingWriteFlusher flusher;

	/// <summary>
	/// Shares a car saved by hand at the car when the driver switched sharing on.
	/// </summary>
	private readonly IAvailabilitySender availability;

	/// <summary>
	/// The consent to show the exact space, which ends with the alerts because without them the app does not notice that the car left.
	/// </summary>
	private readonly IOccupiedSpaceConsent occupiedSpaceConsent;

	/// <summary>
	/// Plans and removes the alerts before the paid hours.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner;

	/// <summary>
	/// Plans the reminders that the residents' card expires.
	/// </summary>
	private readonly ICardExpiryReminderPlanner cardReminders;

	/// <summary>
	/// Draws the home screen widget again.
	/// </summary>
	private readonly ICarWidgetUpdater widget;

	/// <summary>
	/// Plans the alarms of the saved timer again when a car parked later took the place of the one shown.
	/// </summary>
	private readonly TimerRestorer timers;

	/// <summary>
	/// The shared car (ADR-0058).
	/// </summary>
	private readonly CarShareRoleChange sharing;

	/// <summary>
	/// Decides about the parked car.
	/// </summary>
	private readonly ICarDecider decider;

	/// <summary>
	/// Whether the alerts before the paid hours could be shown when last asked, so that the screen does not promise one that cannot.
	/// </summary>
	private bool paidHoursAlertsAllowed;

	/// <summary>
	/// The details of the server's answer about a car of another account, in memory only, with the parking they belong to.
	/// </summary>
	private (DateTimeOffset ParkedAt, string Text)? sharedDetail;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarViewModel"/> class; the saved car is read by <see cref="LoadAsync"/>.
	/// </summary>
	/// <param name="settings">Keeps the car.</param>
	/// <param name="launcher">Opens the walking directions.</param>
	/// <param name="spot">The screen that knows where the user is.</param>
	/// <param name="toast">Shows the messages of the Car tab.</param>
	/// <param name="clock">Clock that stamps the saved position and measures the timer.</param>
	/// <param name="alarms">Schedules and cancels the reminders of the timer.</param>
	/// <param name="notifier">Asks for the permission to show notifications.</param>
	/// <param name="alertCoordinator">Starts and stops the background service that follows the alerts switch.</param>
	/// <param name="activity">Asks for the permission to read the physical activity.</param>
	/// <param name="flusher">Writes the pending change of the parked car when the network returns.</param>
	/// <param name="availability">Shares a car saved by hand at the car when the driver switched sharing on.</param>
	/// <param name="occupiedSpaceConsent">The consent to show the exact space, which is withdrawn when the alerts are switched off.</param>
	/// <param name="planner">Plans and removes the alerts before the paid hours.</param>
	/// <param name="cardReminders">Plans the card expiry reminders when the app opens and when the network returns.</param>
	/// <param name="widget">Draws the home screen widget again when the car or the timer changed.</param>
	/// <param name="timers">Plans the alarms of a car parked later from another phone.</param>
	/// <param name="sharing">The shared car and what happens when its side changes.</param>
	/// <param name="decider">Decides about the parked car.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	public CarViewModel(ISettingsStore settings, ILinkLauncher launcher, SpotCheckViewModel spot, ToastViewModel toast, TimeProvider clock, IAlarmScheduler alarms, INotifier notifier, IParkingAlertCoordinator alertCoordinator, IActivityRecognitionPermissions activity, IPendingWriteFlusher flusher, IAvailabilitySender availability, IOccupiedSpaceConsent occupiedSpaceConsent, IMoveCarAlertPlanner planner, ICardExpiryReminderPlanner cardReminders, ICarWidgetUpdater widget, TimerRestorer timers, CarShareRoleChange sharing, ICarDecider decider)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(launcher);
		ArgumentNullException.ThrowIfNull(spot);
		ArgumentNullException.ThrowIfNull(toast);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(alarms);
		ArgumentNullException.ThrowIfNull(notifier);
		ArgumentNullException.ThrowIfNull(alertCoordinator);
		ArgumentNullException.ThrowIfNull(activity);
		ArgumentNullException.ThrowIfNull(flusher);
		ArgumentNullException.ThrowIfNull(availability);
		ArgumentNullException.ThrowIfNull(occupiedSpaceConsent);
		ArgumentNullException.ThrowIfNull(planner);
		ArgumentNullException.ThrowIfNull(cardReminders);
		ArgumentNullException.ThrowIfNull(widget);
		ArgumentNullException.ThrowIfNull(timers);
		ArgumentNullException.ThrowIfNull(sharing);
		ArgumentNullException.ThrowIfNull(decider);
		this.settings = settings;
		this.launcher = launcher;
		this.spot = spot;
		this.toast = toast;
		this.clock = clock;
		this.alarms = alarms;
		this.notifier = notifier;
		this.alertCoordinator = alertCoordinator;
		this.activity = activity;
		this.flusher = flusher;
		this.availability = availability;
		this.occupiedSpaceConsent = occupiedSpaceConsent;
		this.planner = planner;
		this.cardReminders = cardReminders;
		this.widget = widget;
		this.timers = timers;
		this.sharing = sharing;
		this.decider = decider;
		Subscribe();
		refreshTimer = clock.CreateTimer(_ => NotifyChanged(), null, RefreshEvery, RefreshEvery);
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether another account uses this car too, or this account uses another's.
	/// </summary>
	public bool IsShared => sharing.Store.IsShared;

	/// <summary>
	/// Gets a value indicating whether sharing matters, so that opening the Car tab reads the car again.
	/// </summary>
	public bool IsSharingPossible => sharing.Store.IsSharingPossible;

	/// <summary>
	/// Gets the rule, the hours and the cautions of the server's answer for the second person of a shared car; empty otherwise.
	/// </summary>
	public string SharedDetailText => Car is { } car && sharedDetail is { } detail && detail.ParkedAt == car.Time ? detail.Text : string.Empty;

	/// <summary>
	/// Gets the saved car, or <see langword="null"/> when none is saved.
	/// </summary>
	public ParkedCar? Car { get; private set; }

	/// <summary>
	/// Gets the running parking timer, or <see langword="null"/> when none runs.
	/// </summary>
	public ParkingTimer? Timer { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the parking alerts are on; they are on by default.
	/// </summary>
	public bool AlertsEnabled { get; private set; } = true;

	/// <summary>
	/// Gets the length in minutes that the timer form holds.
	/// </summary>
	public int Minutes { get; private set; } = DefaultMinutes;

	/// <summary>
	/// Gets the time left of the running timer in the short form <c>0:28</c>, or an empty text when no timer runs.
	/// </summary>
	public string TimeLeftText => Timer is null ? string.Empty : TimerText.Compact(Timer.Remaining(clock.GetLocalNow()));

	/// <summary>
	/// Gets the line beside the ring: when the paid time ends, or that it is over; <see langword="null"/> when no timer runs.
	/// </summary>
	public string? EndsText => Timer is null ? null : TimerText.EndsAt(Timer, clock.GetLocalNow(), clock.LocalTimeZone);

	/// <summary>
	/// Gets the reminder line beside the ring: when the reminder comes, or that less than 15 minutes are left or that the time is over;
	/// empty when no timer runs.
	/// </summary>
	public string ReminderText
	{
		get
		{
			if (Timer is null)
			{
				return string.Empty;
			}

			return Tone switch
			{
				TimerTone.Over => CarTabTexts.ReminderOver,
				TimerTone.Warn => ResourceText.Format(CarTabTexts.ReminderWarn, (int)WarnBelow.TotalMinutes),
				_ => ResourceText.Format(CarTabTexts.ReminderCalm, ClockText.ShortTime(ToLocal(Timer.End - ParkingTimer.WarningBefore))),
			};
		}
	}

	/// <summary>
	/// Gets what the Car tab shows under the title while the car has no address in words.
	/// </summary>
	public static string PositionText => CarTabTexts.SavedPosition;

	/// <summary>
	/// Gets the line of the timer card while no timer runs, with the minutes before the end at which the reminder comes.
	/// </summary>
	public static string TimerNoneText => ResourceText.Format(CarTabTexts.TimerNoneLine, (int)ParkingTimer.WarningBefore.TotalMinutes);

	/// <summary>
	/// Gets a value indicating whether "+30 min" is offered: only while a timer exists, so that it never starts a timer by surprise.
	/// </summary>
	public bool CanAddTime => Timer is not null;

	/// <summary>
	/// Gets the title of the timer sheet: "Change the timer" while a timer runs, "Parking timer" otherwise.
	/// </summary>
	public string SheetTitle => Timer is null ? CarTabTexts.SheetTitleNew : CarTabTexts.SheetTitleChange;

	/// <summary>
	/// Gets the text of the primary button of the timer sheet: "Update timer" while a timer runs, "Start timer" otherwise.
	/// </summary>
	public string StartLabel => Timer is null ? CarTabTexts.StartTimer : CarTabTexts.UpdateTimer;

	/// <summary>
	/// Gets the line of the timer sheet with the end and the reminder of a timer that would start now with the length of the form.
	/// </summary>
	public string SheetEndsText
	{
		get
		{
			var end = clock.GetLocalNow().AddMinutes(Minutes);
			return ResourceText.Format(CarTabTexts.SheetEnds, ClockText.ShortTime(end), ClockText.ShortTime(end - ParkingTimer.WarningBefore));
		}
	}

	/// <summary>
	/// Gets a value indicating whether the length of the form can still be made shorter by one step.
	/// </summary>
	public bool CanShorten => Minutes > MinMinutes;

	/// <summary>
	/// Gets a value indicating whether the length of the form can still be made longer by one step.
	/// </summary>
	public bool CanLengthen => Minutes < MaxMinutes;

	/// <summary>
	/// Gets how urgent the timer is: calm, warn below 15 minutes, over once the end passed.
	/// </summary>
	public TimerTone Tone
	{
		get
		{
			if (Timer is null)
			{
				return TimerTone.Calm;
			}

			var left = Timer.Remaining(clock.GetLocalNow());
			if (left <= TimeSpan.Zero)
			{
				return TimerTone.Over;
			}

			return left < WarnBelow ? TimerTone.Warn : TimerTone.Calm;
		}
	}

	/// <summary>
	/// Gets how much of the timer is left, as a whole percentage from 0 to 100, which the ring draws.
	/// </summary>
	public int RingPercent
	{
		get
		{
			if (Timer is null || Timer.Minutes <= 0)
			{
				return 0;
			}

			var share = Timer.Remaining(clock.GetLocalNow()) / TimeSpan.FromMinutes(Timer.Minutes);
			return (int)Math.Round(Math.Clamp(share, 0, 1) * 100);
		}
	}

	/// <summary>
	/// Gets a value indicating whether the badge of the Car tab is shown: while a car is saved, or while a timer runs that is not over (an over timer without a car would
	/// show a red "0:00" beside the empty state).
	/// </summary>
	public bool ChipVisible => Car is not null || IsTimerRunning;

	/// <summary>
	/// Gets a value indicating whether a timer is set and not over yet.
	/// </summary>
	public bool IsTimerRunning => Timer is not null && Tone != TimerTone.Over;

	/// <summary>
	/// Gets the visible text of the badge: the time left while a timer runs, otherwise empty (the badge is a dot).
	/// </summary>
	public string BadgeText => TimeLeftText;

	/// <summary>
	/// Gets the word that goes with the badge for a reader who does not see it: "left" or "over" while a timer runs, "car saved" otherwise.
	/// </summary>
	public string BadgeHint
	{
		get
		{
			if (Timer is null)
			{
				return CarTabTexts.BadgeCarSaved;
			}

			return Tone == TimerTone.Over ? CarTabTexts.BadgeOver : CarTabTexts.TimerLeftWord;
		}
	}

	/// <summary>
	/// Gets the accessible name of the Car tab: "Car, 28 minutes left", "Car, time is over", "Car, saved" or "Car".
	/// </summary>
	public string TabName
	{
		get
		{
			if (Timer is { } timer)
			{
				var left = timer.Remaining(clock.GetLocalNow());
				return left <= TimeSpan.Zero ? CarTabTexts.TabCarOver : ResourceText.Format(CarTabTexts.TabCarLeft, TimerText.Spoken(left));
			}

			return Car is null ? CarTabTexts.TabCar : CarTabTexts.TabCarSaved;
		}
	}

	/// <summary>
	/// Gets a value indicating whether the timer sheet is open.
	/// </summary>
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets where the car is in words, or <see cref="PositionText"/> when the car was saved from a position without an address; empty when no car is saved.
	/// </summary>
	public string AddressText
	{
		get
		{
			if (Car is null)
			{
				return string.Empty;
			}

			return Car.PlaceKind switch
			{
				ParkingPlaceKind.CarParkGuessed => NameCarPark(CarTabTexts.CarParkGuessed, CarTabTexts.CarParkGuessedNamed, Car.Where),
				ParkingPlaceKind.CarParkConfirmed => NameCarPark(CarTabTexts.CarParkConfirmed, CarTabTexts.CarParkConfirmedNamed, Car.Where),
				_ => string.IsNullOrEmpty(Car.Where) ? PositionText : Car.Where,
			};
		}
	}

	/// <summary>
	/// Gets when the car was parked, in words; empty when no car is saved.
	/// </summary>
	public string ParkedText => Car is null ? string.Empty : ResourceText.Format(CarTabTexts.ParkedLine, ClockText.DateTime(ToLocal(Car.Time)));

	/// <summary>
	/// Gets what the app said when the car was parked; empty when unknown.
	/// </summary>
	public string AppSaid => Car switch
	{
		null or { PlaceKind: ParkingPlaceKind.CarParkConfirmed } or { Status.Length: 0 } => string.Empty,
		{ PlaceKind: ParkingPlaceKind.CarParkGuessed } guessed => CarParkTextFormatter.OnlyOnStreet(guessed.Status),
		_ => Car.Status,
	};

	/// <summary>
	/// Gets the line that says when the paid hours start where the car stands and, when notifications are allowed and the alert is
	/// still ahead, when the app warns; empty when no alert is planned for the car.
	/// </summary>
	public string PaidHoursText
	{
		get
		{
			var now = clock.GetUtcNow();
			if (Car is null || Car.IsInCarPark || planner.CurrentPlan?.NextStartAfter(now) is not { } start)
			{
				return string.Empty;
			}

			var warns = paidHoursAlertsAllowed && MoveCarPlan.IsAlertAhead(start, now);
			return MoveCarTextFormatter.Line(start, warns, now, CultureInfo.CurrentUICulture);
		}
	}

	/// <summary>
	/// Gets a value indicating whether the driver can say that the car is in a car park: a car is saved and the driver did not say so yet.
	/// </summary>
	public bool CanSayCarPark => Car is { PlaceKind: not ParkingPlaceKind.CarParkConfirmed };

	/// <summary>
	/// Gets a value indicating whether the car is in a car park, by the guess of the app or the word of the driver, so that the driver can
	/// say that it is on the street and no parking space can be chosen.
	/// </summary>
	public bool IsInCarPark => Car is { IsInCarPark: true };

	/// <summary>
	/// Gets the text of the popup of the car marker on the map, with the HTML escaped; empty when no car is saved.
	/// </summary>
	public string PopupHtml => Car is null ? string.Empty : $"<b>{System.Net.WebUtility.HtmlEncode(CarTabTexts.PopupTitle)}</b><br>{System.Net.WebUtility.HtmlEncode(ResourceText.Format(CarTabTexts.PopupParked, ClockText.DateTime(ToLocal(Car.Time))))}";
	#endregion

	#region Events
	/// <summary>
	/// Occurs when the user asked to see the car on the map.
	/// </summary>
	public event EventHandler<ValueEventArgs<MapViewRequest>>? ShowRequested;
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the saved car, timer and alerts switch. Call it when the screen starts and when the user comes back to the app, because
	/// the background service saves a parked car while the app is away. The alerts before the paid hours are refreshed without being
	/// waited for, so that the screen does not wait for the network.
	/// </summary>
	/// <returns>A task that completes when the values were read.</returns>
	public async Task LoadAsync()
	{
		_ = await sharing.Store.RefreshAsync().ConfigureAwait(false);
		await ReadAsync().ConfigureAwait(false);
		await FollowSharedTimerAsync().ConfigureAwait(false);
		_ = planner.RefreshAsync();
		_ = cardReminders.RefreshAsync();
		_ = widget.RefreshAsync();
		if (Car is { Status.Length: 0 } restored)
		{
			// A parked car restored from the server has no headline: the server keeps decision codes only (ADR-0043), so the place is checked again.
			await RedecideAsync(restored, notify: false).ConfigureAwait(false);
		}

		// A change can be lost while no screen listens, in a detection in the background: it is said at the next opening.
		if (sharing.Store.TakeDroppedChange())
		{
			ShowChangeDropped();
		}
	}

	/// <summary>
	/// Handles the return of the network: writes the pending change of the parked car, reads the car again and checks its place again,
	/// so that the headline is rebuilt and a changed answer updates the notification (ADR-0043 section 5). The alerts before
	/// the paid hours are refreshed too (ADR-0056).
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the pending write was tried and the place was checked again.</returns>
	public async Task HandleNetworkReturnedAsync(CancellationToken cancellationToken = default)
	{
		_ = await flusher.FlushAsync(cancellationToken).ConfigureAwait(false);
		_ = await sharing.Store.RefreshAsync(force: true, cancellationToken).ConfigureAwait(false);
		await ReadAsync().ConfigureAwait(false);
		await FollowSharedTimerAsync().ConfigureAwait(false);
		if (Car is { } car)
		{
			await RedecideAsync(car, notify: true).ConfigureAwait(false);
		}

		await planner.RefreshAsync(cancellationToken).ConfigureAwait(false);
		await cardReminders.RefreshAsync(cancellationToken).ConfigureAwait(false);
		_ = widget.RefreshAsync(cancellationToken);
	}

	/// <summary>
	/// Opens the timer sheet. While no timer runs and the last answer knows the maximum stay of the zone, the form starts with that
	/// length, as the first version did, so that one tap on start covers the time the zone allows.
	/// </summary>
	public void OpenTimerSheet()
	{
		if (Timer is null && spot.LastMaxStayMinutes is { } maximum)
		{
			Minutes = maximum;
		}

		IsOpen = true;
		NotifyChanged();
	}

	/// <summary>
	/// Closes the timer sheet.
	/// </summary>
	public void Close()
	{
		IsOpen = false;
		NotifyChanged();
	}

	/// <summary>
	/// Saves the car at the position or pin that is on screen, together with the headline the app showed. The second person of a shared car
	/// stores no headline and asks the server after the save. While the side was never read, a place that only the card of this account makes
	/// free is stored as not checked.
	/// </summary>
	/// <returns>A task with <see langword="true"/> when the car was saved; <see langword="false"/> when there is no position yet, or a change of
	/// sharing dropped the save.</returns>
	public async Task<bool> SaveHereAsync()
	{
		if (spot.CurrentPosition is not { } at)
		{
			toast.Show(CarTabTexts.ToastNoPosition);
			return false;
		}

		// The second person of a shared car keeps no headline of its own card: the server is asked after the save.
		var role = await decider.ReadRoleAsync().ConfigureAwait(false);
		var isAsked = role == CarShareRole.Member;
		var car = new ParkedCar(at, clock.GetLocalNow(), isAsked ? string.Empty : spot.LastHeadline, string.Empty, FreshAccuracyAt(at));
		if (role is null)
		{
			car = car with { Status = await HeadlineToKeepAsync(car).ConfigureAwait(false) };
		}

		if (await settings.SaveCarAsync(car).ConfigureAwait(false) == CarSaveOutcome.DroppedBySharing)
		{
			return false;
		}

		Car = car;
		NotifyChanged();
		toast.Show(CarTabTexts.ToastCarSaved);
		ShareHandSavedCar(at);
		_ = widget.RefreshAsync();
		_ = PlanHandSavedCarAsync(car);
		if (isAsked)
		{
			await RedecideAsync(car, notify: false).ConfigureAwait(false);
		}

		return true;
	}

	/// <summary>
	/// Moves the saved car to the parking space the driver chose. Only the point changes: the time, the accuracy, the words, the
	/// headline and the timer stay, because a new time would make a departure that already began count for nothing. Nothing is shared.
	/// </summary>
	/// <param name="expected">The car the space was chosen for.</param>
	/// <param name="space">The chosen space.</param>
	/// <param name="cancellationToken">Cancels before the write.</param>
	/// <returns>A task with how the move ended. When the car was not moved, the user is told why.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="expected"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The move was cancelled before the write.</exception>
	public async Task<SpaceMoveOutcome> MoveToSpaceAsync(ParkedCar expected, GeoPoint space, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(expected);
		ParkedCar moved;
		try
		{
			// The background watcher saves cars straight into the store without telling this view model, so the store is asked again.
			var stored = await settings.GetCarAsync().ConfigureAwait(false);
			if (stored is null || stored.Time != expected.Time)
			{
				Car = stored;
				NotifyChanged();
				toast.Show(CarTabTexts.SpaceChoiceCarGone);
				return SpaceMoveOutcome.CarGone;
			}

			cancellationToken.ThrowIfCancellationRequested();
			moved = stored with { Point = space, SpaceConfirmed = true, PlaceKind = ParkingPlaceKind.Street };
			if (await settings.SaveCarAsync(moved).ConfigureAwait(false) == CarSaveOutcome.DroppedBySharing)
			{
				return SpaceMoveOutcome.NotSaved;
			}
		}
		catch (InvalidOperationException)
		{
			// The store documents InvalidOperationException for a refused write and for saved data it cannot read.
			toast.Show(CarTabTexts.SpaceChoiceSaveFailed);
			return SpaceMoveOutcome.NotSaved;
		}

		Car = moved;
		NotifyChanged();
		_ = planner.ReplanAsync(moved, CancellationToken.None);
		_ = widget.RefreshAsync(CancellationToken.None);
		return SpaceMoveOutcome.Moved;
	}

	/// <summary>
	/// Records that the driver said the car is in a car park: the rules of the street are no longer shown, and a space that was confirmed on
	/// the street is given up, so that nobody sees it as taken by this car.
	/// </summary>
	/// <returns>A task that completes when the car was saved, or the driver was told why not.</returns>
	public async Task SayInCarParkAsync()
	{
		// Only a guess carries the name of a car park; anything else is an address on the street.
		var changed = await ChangePlaceKindAsync(stored => stored with
		{
			PlaceKind = ParkingPlaceKind.CarParkConfirmed,
			SpaceConfirmed = false,
			Where = stored.IsInCarPark ? stored.Where : string.Empty,
		}).ConfigureAwait(false);
		if (changed is not null)
		{
			await planner.CancelAsync().ConfigureAwait(false);
			_ = widget.RefreshAsync();
		}
	}

	/// <summary>
	/// Records that the driver said the car is on the street and checks the rules of its place again. The stop is not reported to others
	/// any more: it happened too long ago to be of use.
	/// </summary>
	/// <returns>A task that completes when the car was saved and its place checked, or the driver was told why not.</returns>
	public async Task SayOnStreetAsync()
	{
		if (await ChangePlaceKindAsync(stored => stored with { PlaceKind = ParkingPlaceKind.Street, Where = string.Empty }).ConfigureAwait(false) is { } changed)
		{
			_ = planner.ReplanAsync(changed);
			_ = widget.RefreshAsync();
			await RedecideAsync(changed, notify: false).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Checks the place of the saved car again without a notification, for a car that was moved to a parking space.
	/// </summary>
	/// <returns>A task that completes when the place was checked, or at once when no car is saved.</returns>
	public Task RecheckPlaceAsync() => Car is { } current ? RedecideAsync(current, notify: false) : Task.CompletedTask;

	/// <summary>
	/// Opens Google Maps with walking directions to the car.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task that completes when the link was handed to the launcher.</returns>
	public Task WalkToCarAsync(CancellationToken cancellationToken = default)
	{
		return Car is null ? Task.CompletedTask : launcher.OpenAsync(NavigationLinks.GoogleMapsWalking(Car.Point), cancellationToken);
	}

	/// <summary>
	/// Asks the screen to show the car on the map.
	/// </summary>
	public void ShowOnMap()
	{
		if (Car is null)
		{
			return;
		}

		ShowRequested?.Invoke(this, new ValueEventArgs<MapViewRequest>(new MapViewRequest(Car.Point, 18)));
	}

	/// <summary>
	/// Forgets the saved car and its timer, as leaving the spot ends the parking time, and offers "Undo" for
	/// <see cref="UndoDuration"/> because the button sits where a thumb can hit it by mistake. A car parked later, from another phone,
	/// stays and is shown; a car that somebody else already removed cannot be brought back with "Undo".
	/// </summary>
	/// <returns>A task that completes when the car was forgotten.</returns>
	public async Task ForgetAsync()
	{
		var forgotten = Car;
		var stopped = Timer;
		var sharedChanges = sharing.Count;
		var isSideUnread = sharing.Store.Current is null;
		var outcome = CarLeaveOutcome.AlreadyGone;
		if (forgotten is null)
		{
			await StopTimerAsync().ConfigureAwait(false);
		}
		else
		{
			outcome = await settings.LeaveCarAsync(forgotten).ConfigureAwait(false);
			if (outcome == CarLeaveOutcome.NewerCar)
			{
				await ShowNewerCarAsync().ConfigureAwait(false);
				return;
			}
		}

		// The account got another car meanwhile: nothing of it was cleared, and its reminders stay.
		if (sharedChanges != sharing.Count)
		{
			return;
		}

		// The same for a phone that only now learns that it is the second person's: the car of the other person stays, and is shown.
		if (isSideUnread && sharing.Store.Current?.Role == CarShareRole.Member)
		{
			await LoadAsync().ConfigureAwait(false);
			return;
		}

		if (forgotten is not null)
		{
			await alarms.CancelAsync(ReminderGroup.Timer).ConfigureAwait(false);
			Timer = null;
		}

		Car = null;
		NotifyChanged();

		// After the clear, so that a refresh that runs in between finds no car and cannot plan the alerts again.
		await planner.CancelAsync().ConfigureAwait(false);
		_ = widget.RefreshAsync();
		if (forgotten is null)
		{
			return;
		}

		var message = stopped is null ? CarTabTexts.CarCleared : CarTabTexts.CarClearedTimerStopped;
		if (outcome == CarLeaveOutcome.AlreadyGone)
		{
			toast.Show(message);
			return;
		}

		toast.Show(message, UndoDuration, new ToastAction(CarTabTexts.Undo, () => sharing.Count == sharedChanges ? UndoForgetAsync(forgotten, stopped) : Task.CompletedTask));
	}

	/// <summary>
	/// Switches the parking alerts on or off and starts or stops the background service to match. Switching them on also asks for
	/// the permission to show notifications and for the physical activity (without it the alerts still work but use more battery,
	/// which the user is told) and, when the service cannot run yet, says that the location must be allowed all the time. Switching them
	/// off also withdraws the consent to show the exact space (ADR-0054).
	/// </summary>
	/// <param name="enabled">Whether the alerts are on.</param>
	/// <returns>A task that completes when the switch is saved and the service follows it.</returns>
	public async Task SetAlertsAsync(bool enabled)
	{
		await settings.SaveAlertsEnabledAsync(enabled).ConfigureAwait(false);
		AlertsEnabled = enabled;
		NotifyChanged();
		var activityRefused = false;
		if (enabled)
		{
			await notifier.RequestPermissionAsync().ConfigureAwait(false);
			activityRefused = !await activity.IsGrantedAsync().ConfigureAwait(false) && !await activity.RequestAsync().ConfigureAwait(false);
		}

		var running = await alertCoordinator.ApplyAsync().ConfigureAwait(false);
		if (enabled && !running)
		{
			toast.Show(CarTabTexts.ToastAllowAlways);
		}
		else if (activityRefused)
		{
			toast.Show(CarTabTexts.ToastAllowActivity);
		}
		else if (!enabled && (await occupiedSpaceConsent.WithdrawAsync().ConfigureAwait(false)).IsFailure && occupiedSpaceConsent.IsOn != false)
		{
			toast.Show(OccupiedSpaceTexts.ToastWithdrawFailed);
		}
	}

	/// <summary>
	/// Sets the length that the timer form holds, for example from a preset button.
	/// </summary>
	/// <param name="minutes">The length in minutes; it is limited only when the timer starts.</param>
	public void SetMinutes(int minutes)
	{
		Minutes = minutes;
		NotifyChanged();
	}

	/// <summary>
	/// Makes the length of the form one step (<see cref="StepMinutes"/>) shorter, not below <see cref="MinMinutes"/>.
	/// </summary>
	public void Shorten() => SetMinutes(Math.Clamp(Minutes - StepMinutes, MinMinutes, MaxMinutes));

	/// <summary>
	/// Makes the length of the form one step (<see cref="StepMinutes"/>) longer, not above <see cref="MaxMinutes"/>.
	/// </summary>
	public void Lengthen() => SetMinutes(Math.Clamp(Minutes + StepMinutes, MinMinutes, MaxMinutes));

	/// <summary>
	/// Starts a timer of the length the form holds, from now.
	/// </summary>
	/// <returns>A task with <see langword="true"/> when the timer started.</returns>
	public Task<bool> StartTimerAsync() => ApplyTimerAsync(ParkingTimer.StartingAt(Minutes, clock.GetLocalNow()));

	/// <summary>
	/// Adds <see cref="ExtensionMinutes"/> to the end of the running timer; a timer that is over starts again for that length from now.
	/// Without a timer nothing happens: the button is not offered then, and a timer must never start by surprise.
	/// </summary>
	/// <returns>A task with <see langword="true"/> when the timer was set.</returns>
	public Task<bool> AddTimeAsync()
	{
		if (Timer is not { } running)
		{
			return Task.FromResult(false);
		}

		var now = clock.GetLocalNow();
		var timer = running.Remaining(now) > TimeSpan.Zero
			? new ParkingTimer(running.End.AddMinutes(ExtensionMinutes), running.Minutes + ExtensionMinutes)
			: ParkingTimer.StartingAt(ExtensionMinutes, now);
		return ApplyTimerAsync(timer);
	}

	/// <summary>
	/// Starts the given timer: asks for the permission to notify, replaces the scheduled reminders, saves the timer and tells the
	/// user. When the phone only allows inexact alarms the user is told and the system screen for exact alarms opens.
	/// </summary>
	/// <param name="timer">The timer to run.</param>
	/// <returns>A task with <see langword="true"/> when the timer started; <see langword="false"/> when notifications were refused.</returns>
	public async Task<bool> ApplyTimerAsync(ParkingTimer timer)
	{
		ArgumentNullException.ThrowIfNull(timer);
		if (!await notifier.RequestPermissionAsync().ConfigureAwait(false))
		{
			toast.Show(CarTabTexts.ToastAllowNotifications);
			return false;
		}

		if (await RunTimerAsync(timer).ConfigureAwait(false) is not { } precision)
		{
			return false;
		}

		var message = ResourceText.Format(CarTabTexts.TimerSetToast, TimerText.Length(timer.Minutes));
		if (precision == AlarmPrecision.Inexact)
		{
			toast.Show($"{message}. {CarTabTexts.AllowExactAlarms}");
			await alarms.OpenExactAlarmSettingsAsync().ConfigureAwait(false);
			return true;
		}

		toast.Show(message);
		return true;
	}

	/// <summary>
	/// Stops the timer: forgets it and cancels its reminders.
	/// </summary>
	/// <returns>A task that completes when the timer is stopped.</returns>
	public async Task StopTimerAsync()
	{
		if (await settings.ClearTimerAsync().ConfigureAwait(false) == CarSaveOutcome.DroppedBySharing)
		{
			// The reminders are replaced with those of the car of now; cancelling here would remove them again.
			return;
		}

		await alarms.CancelAsync(ReminderGroup.Timer).ConfigureAwait(false);
		Timer = null;
		NotifyChanged();
		_ = widget.RefreshAsync();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// While the car is shared, the other phone may have started or changed the timer: this phone's reminders follow it, so that both phones
	/// ring. A missing timer cancels nothing, because it can be an old or a failed read.
	/// </summary>
	/// <returns>A task that completes when done.</returns>
	private async Task FollowSharedTimerAsync()
	{
		if (sharing.Store.IsShared)
		{
			_ = await timers.RestoreAsync().ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Shows the car that was parked after the one the driver left, and brings the alarms in line with it.
	/// </summary>
	/// <returns>A task that completes when the car was read and the driver was told.</returns>
	private async Task ShowNewerCarAsync()
	{
		await ReadAsync().ConfigureAwait(false);
		if (Timer is null)
		{
			await alarms.CancelAsync(ReminderGroup.Timer).ConfigureAwait(false);
		}

		_ = await timers.RestoreAsync().ConfigureAwait(false);
		_ = planner.RefreshAsync();
		_ = widget.RefreshAsync();
		toast.Show(CarTabTexts.CarNotClearedNewer);
	}

	/// <summary>
	/// Plans the alerts of a car saved by hand and asks for the permission to notify only when there is an alert to show.
	/// </summary>
	/// <param name="car">The saved car.</param>
	/// <returns>A task that completes when the alerts are planned and the permission was answered.</returns>
	private async Task PlanHandSavedCarAsync(ParkedCar car)
	{
		await planner.ReplanAsync(car).ConfigureAwait(false);
		if (planner.CurrentPlan is { } plan && plan.Reminders(clock.GetUtcNow()).Count > 0)
		{
			_ = await notifier.RequestPermissionAsync().ConfigureAwait(false);
			paidHoursAlertsAllowed = await notifier.ArePaidHoursAlertsAllowedAsync().ConfigureAwait(false);
			NotifyChanged();
		}
	}

	/// <summary>
	/// Names the car park the car is in, when its name is known.
	/// </summary>
	/// <param name="unnamed">The text without a name.</param>
	/// <param name="named">The text with a place for the name.</param>
	/// <param name="name">The name; empty when unknown.</param>
	/// <returns>The text to show.</returns>
	private static string NameCarPark(string unnamed, string named, string name) => string.IsNullOrEmpty(name) ? unnamed : ResourceText.Format(named, name);

	/// <summary>
	/// Changes the saved car after the driver said where it stands, unless it was cleared or replaced meanwhile.
	/// </summary>
	/// <param name="change">Gives the changed car.</param>
	/// <returns>A task with the changed car, or <see langword="null"/> when nothing was changed and the driver was told why.</returns>
	private async Task<ParkedCar?> ChangePlaceKindAsync(Func<ParkedCar, ParkedCar> change)
	{
		var shown = Car;
		try
		{
			// The background watcher saves cars straight into the store without telling this view model, so the store is asked again.
			var stored = await settings.GetCarAsync().ConfigureAwait(false);
			if (stored is null || stored.Time != shown?.Time)
			{
				Car = stored;
				NotifyChanged();
				toast.Show(CarTabTexts.SpaceChoiceCarGone);
				return null;
			}

			var changed = change(stored);
			if (await settings.SaveCarAsync(changed).ConfigureAwait(false) == CarSaveOutcome.DroppedBySharing)
			{
				return null;
			}

			Car = changed;
			NotifyChanged();
			return changed;
		}
		catch (InvalidOperationException)
		{
			// The store documents InvalidOperationException for a refused write and for saved data it cannot read.
			toast.Show(CarTabTexts.PlaceKindSaveFailed);
			return null;
		}
	}

	/// <summary>
	/// Reads the saved car, timer and alerts switch.
	/// </summary>
	/// <returns>A task that completes when the values were read.</returns>
	private async Task ReadAsync()
	{
		Car = await settings.GetCarOrNoneAsync().ConfigureAwait(false);
		Timer = await settings.GetTimerOrNoneAsync().ConfigureAwait(false);
		AlertsEnabled = await settings.GetAlertsEnabledAsync().ConfigureAwait(false);
		paidHoursAlertsAllowed = await notifier.ArePaidHoursAlertsAllowedAsync().ConfigureAwait(false);
		NotifyChanged();
	}

	/// <summary>
	/// Checks the place of the parked car again and keeps the new headline in memory (it is not written to the server). A headline that
	/// differs from an earlier one is announced as a notification when <paramref name="notify"/> is set.
	/// </summary>
	/// <param name="car">The parked car.</param>
	/// <param name="notify">Whether a changed headline is announced.</param>
	/// <returns>A task that completes when the check ended.</returns>
	private async Task RedecideAsync(ParkedCar car, bool notify)
	{
		if (car.PlaceKind == ParkingPlaceKind.CarParkConfirmed)
		{
			return;
		}

		var role = await decider.ReadRoleAsync().ConfigureAwait(false);
		if (role is null or CarShareRole.Member)
		{
			// With the side never read, only a place that is not checked takes the place of the check of the spot.
			var decided = await decider.DecideAsync(car, car.AccuracyMetres).ConfigureAwait(false);
			if (role == CarShareRole.Member || !decided.IsAnswered)
			{
				await ShowDecisionAsync(car, decided, notify).ConfigureAwait(false);
				return;
			}
		}

		sharedDetail = null;
		if (spot.IsTracking)
		{
			return;
		}

		await spot.CheckParkedPlaceAsync(car.Point, null).ConfigureAwait(false);
		var headline = spot.LastHeadline;
		if (string.IsNullOrEmpty(headline) || string.Equals(headline, car.Status, StringComparison.Ordinal))
		{
			return;
		}

		// The check takes a while: a car that was cleared, moved or replaced meanwhile must not come back.
		if (Car != car)
		{
			return;
		}

		Car = car with { Status = headline };
		NotifyChanged();
		if (notify && car.Status.Length > 0)
		{
			await notifier.NotifyAsync(CarTabTexts.StatusUpdatedTitle, AppSaid).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Gives the headline to store with a car that is saved while the side was never read.
	/// </summary>
	/// <param name="car">The car, with the headline of the screen.</param>
	/// <returns>A task with the headline of the screen, or that of "not checked".</returns>
	private async Task<string> HeadlineToKeepAsync(ParkedCar car)
	{
		var decided = await decider.DecideAsync(car, car.AccuracyMetres).ConfigureAwait(false);
		return decided.IsAnswered ? car.Status : DecisionTextFormatter.Headline(decided.Decision, CultureInfo.CurrentUICulture);
	}

	/// <summary>
	/// Listens to what changes outside this view model.
	/// </summary>
	private void Subscribe()
	{
		sharing.CarReplaced += OnCarReplaced;
		sharing.Store.Changed += OnPlanChanged;
		sharing.Store.ChangeDropped += OnChangeDropped;
		planner.Changed += OnPlanChanged;
	}

	/// <summary>
	/// Says that a change of the car or its timer was lost because the account got another car.
	/// </summary>
	private void ShowChangeDropped() => toast.Show(CarShareTexts.ChangeDropped, UndoDuration);

	/// <summary>
	/// Shows a decision about the parked car that no check of the spot stands for: the server's answer, or "not checked". It is kept in
	/// memory only.
	/// </summary>
	/// <param name="car">The parked car.</param>
	/// <param name="decided">The decision.</param>
	/// <param name="notify">Whether a changed headline is announced.</param>
	/// <returns>A task that completes when the decision is shown.</returns>
	private async Task ShowDecisionAsync(ParkedCar car, CarDecision decided, bool notify)
	{
		if (Car is not { } shown || !shown.IsParkingOf(car.Time))
		{
			return;
		}

		var culture = CultureInfo.CurrentUICulture;
		var headline = DecisionTextFormatter.Headline(decided.Decision, culture);
		var parts = new[] { DecisionTextFormatter.Detail(decided.Decision, culture), DecisionTextFormatter.Tariff(decided.Decision, culture) }.Concat(DecisionTextFormatter.Notes(decided.Decision, culture));
		sharedDetail = (shown.Time, string.Join(" · ", parts.Where(part => !string.IsNullOrEmpty(part))));
		var changed = decided.IsAnswered && shown.Status.Length > 0 && !string.Equals(headline, shown.Status, StringComparison.Ordinal);
		Car = shown with { Status = headline };
		NotifyChanged();
		if (notify && changed)
		{
			await notifier.NotifyAsync(CarTabTexts.StatusUpdatedTitle, AppSaid).ConfigureAwait(false);
		}
	}

	/// <summary>
	/// Converts a moment to the phone's time zone. The store gives back the saved car and timer in UTC, and the driver
	/// reads the times against the phone's clock.
	/// </summary>
	/// <param name="moment">The moment, in any offset.</param>
	/// <returns>The same moment in the phone's local time.</returns>
	private DateTimeOffset ToLocal(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, clock.LocalTimeZone);

	/// <summary>
	/// Offers a car saved by hand to the availability sender when it was saved at the position of the phone and not at a pin; the sender
	/// itself asks for a fresh and accurate fix. It does not wait for the sender, which never fails (see <see cref="IAvailabilitySender"/>).
	/// </summary>
	/// <param name="at">Where the car was saved.</param>
	private void ShareHandSavedCar(GeoPoint at)
	{
		if (spot.Me is not { } position || position.Fix.Point != at)
		{
			return;
		}

		_ = availability.ReportSavedByHandAsync(at, position.Fix.AccuracyMetres, position.ReceivedAt);
	}

	/// <summary>
	/// Gets the accuracy of the fix the car is saved at, which later decides whether its departure may be shared.
	/// </summary>
	/// <param name="at">Where the car is saved.</param>
	/// <returns>The accuracy in metres, or <see langword="null"/> for a pin or for a fix that is too old to say where the car stands.</returns>
	private double? FreshAccuracyAt(GeoPoint at)
	{
		return spot.Me is { } position && position.Fix.Point == at && clock.GetUtcNow() - position.ReceivedAt < AvailabilityRules.FreshFixLimit
			? position.Fix.AccuracyMetres
			: null;
	}

	/// <summary>
	/// Replaces the scheduled reminders with those of the timer, saves it and makes it the running timer.
	/// </summary>
	/// <param name="timer">The timer to run.</param>
	/// <returns>A task with how exact the alarms are, or <see langword="null"/> when the timer was lost because the car of the account changed.</returns>
	private async Task<AlarmPrecision?> RunTimerAsync(ParkingTimer timer)
	{
		// The stored car, because the background service may have saved one that this screen has not read yet; read before the
		// cancel, so that a request that hangs never leaves the phone without its alarms.
		var parkedAt = await settings.GetSavedCarTimeWithinLimitAsync(clock).ConfigureAwait(false);
		await alarms.CancelAsync(ReminderGroup.Timer).ConfigureAwait(false);
		var precision = await alarms.ScheduleAsync(TimerTextFormatter.Alarms(timer.Plan(clock.GetLocalNow(), Car?.Where ?? string.Empty), CultureInfo.CurrentUICulture, parkedAt)).ConfigureAwait(false);
		if (await settings.SaveTimerAsync(timer).ConfigureAwait(false) == CarSaveOutcome.DroppedBySharing)
		{
			return null;
		}

		Timer = timer;
		NotifyChanged();
		_ = widget.RefreshAsync();
		return precision;
	}

	/// <summary>
	/// Takes back "I left, clear my car": saves the car again and, when the timer has not ended yet, schedules its reminders again
	/// without a message and without asking for permissions, which the first start already got. A car that was saved in the
	/// meantime wins, so nothing is restored then. When the store or the scheduler refuses, the user is told and the screen keeps
	/// what was really saved.
	/// </summary>
	/// <param name="car">The car that was cleared.</param>
	/// <param name="stopped">The timer that was stopped with it, or <see langword="null"/> when none ran.</param>
	/// <returns>A task that completes when the car and the timer are back.</returns>
	private async Task UndoForgetAsync(ParkedCar car, ParkingTimer? stopped)
	{
		try
		{
			// The background watcher saves cars straight into the store without telling this view model, so the store is asked again.
			if (Car is not null || await settings.GetCarOrNoneAsync().ConfigureAwait(false) is not null)
			{
				return;
			}

			if (await settings.SaveCarAsync(car).ConfigureAwait(false) == CarSaveOutcome.DroppedBySharing)
			{
				return;
			}

			Car = car;
			_ = planner.ReplanAsync(car);
			_ = widget.RefreshAsync();
			if (stopped is not null && stopped.Remaining(clock.GetLocalNow()) > TimeSpan.Zero)
			{
				_ = await RunTimerAsync(stopped).ConfigureAwait(false);
				return;
			}
		}
		catch (InvalidOperationException)
		{
			// The store and the scheduler document InvalidOperationException for a refused write or a missing alarm service;
			// a cancellation is no InvalidOperationException and keeps travelling to the caller.
			toast.Show(CarTabTexts.UndoFailed);
		}

		NotifyChanged();
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Draws the tab again when the plan of the paid hours or what is known of sharing changed.
	/// </summary>
	/// <param name="sender">The planner or the shared car.</param>
	/// <param name="e">Nothing.</param>
	private void OnPlanChanged(object? sender, EventArgs e) => NotifyChanged();

	/// <summary>
	/// Says that a change was lost because the account got another car.
	/// </summary>
	/// <param name="sender">The shared car.</param>
	/// <param name="e">Nothing.</param>
	private void OnChangeDropped(object? sender, EventArgs e)
	{
		_ = sharing.Store.TakeDroppedChange();
		ShowChangeDropped();
	}

	/// <summary>
	/// Drops the former car from the screen and loads the car of now.
	/// </summary>
	/// <param name="sender">The shared car.</param>
	/// <param name="e">Nothing.</param>
	private void OnCarReplaced(object? sender, EventArgs e)
	{
		Car = null;
		Timer = null;
		NotifyChanged();
		_ = LoadAsync();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		planner.Changed -= OnPlanChanged;
		sharing.CarReplaced -= OnCarReplaced;
		sharing.Store.Changed -= OnPlanChanged;
		sharing.Store.ChangeDropped -= OnChangeDropped;
		refreshTimer.Dispose();
	}
	#endregion
}
