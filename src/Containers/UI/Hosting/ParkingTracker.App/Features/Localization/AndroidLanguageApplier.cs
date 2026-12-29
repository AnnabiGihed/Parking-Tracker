using Microsoft.Maui.ApplicationModel;
using ParkingTracker.App.Features.ParkingDetection;
using ParkingTracker.Application.Features.Cards.Services.Expiry;
using ParkingTracker.Application.Features.Cars.Services.Widget;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Application.Features.ParkingDetection.Services.MoveCar;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Language;

namespace ParkingTracker.App.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ILanguageApplier"/> of the phone (ADR-0044, section 3): switches the cultures of the process, creates the
///              five notification channels again so that Android renames them in place (same ids, new names), shows the permanent notice again
///              when the background service runs, plans the reminders of the saved timer again through <see cref="TimerRestorer"/>
///              the alerts before the paid hours through <see cref="IMoveCarAlertPlanner"/>
///              and the card expiry reminders through <see cref="ICardExpiryReminderPlanner"/>. It draws the home screen widget again.
///              The text of a reminder still comes from the Domain and stays English until the Domain texts move to resources.
/// </summary>
/// <remarks>
/// This class depends on Android, so it cannot be unit-tested on a PC; the emulator test covers it (docs/architecture.md, section 6.3).
/// </remarks>
public sealed class AndroidLanguageApplier : ILanguageApplier
{
	#region Fields
	/// <summary>
	/// Plans the reminders of the saved timer again.
	/// </summary>
	private readonly TimerRestorer timers;

	/// <summary>
	/// Tells whether the background service, and with it the permanent notice, exists.
	/// </summary>
	private readonly ParkingServiceState service;

	/// <summary>
	/// Plans the alerts before the paid hours again.
	/// </summary>
	private readonly IMoveCarAlertPlanner planner;

	/// <summary>
	/// Plans the card expiry reminders again.
	/// </summary>
	private readonly ICardExpiryReminderPlanner cardReminders;

	/// <summary>
	/// Draws the home screen widget again.
	/// </summary>
	private readonly ICarWidgetUpdater widget;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AndroidLanguageApplier"/> class.
	/// </summary>
	/// <param name="timers">Plans the reminders of the saved timer again.</param>
	/// <param name="service">Tells whether the background service exists.</param>
	/// <param name="planner">Plans the alerts before the paid hours again.</param>
	/// <param name="cardReminders">Plans the card expiry reminders again.</param>
	/// <param name="widget">Draws the home screen widget again.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AndroidLanguageApplier(TimerRestorer timers, ParkingServiceState service, IMoveCarAlertPlanner planner, ICardExpiryReminderPlanner cardReminders, ICarWidgetUpdater widget)
	{
		ArgumentNullException.ThrowIfNull(timers);
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(planner);
		ArgumentNullException.ThrowIfNull(cardReminders);
		ArgumentNullException.ThrowIfNull(widget);
		this.timers = timers;
		this.service = service;
		this.planner = planner;
		this.cardReminders = cardReminders;
		this.widget = widget;
	}
	#endregion

	#region ILanguageApplier Implementation
	/// <inheritdoc />
	public async Task ApplyAsync(AppLanguage language)
	{
		LanguageCulture.Apply(language);
		var context = Platform.AppContext;
		ParkingNotifications.EnsureChannels(context);
		if (service.IsRunning)
		{
			ParkingNotifications.RefreshWatchNotice(context);
		}

		// Not waited for: the new language must show without waiting for the network. The planner never fails, so a failing timer
		// does not stop it.
		_ = planner.RefreshAsync();
		_ = cardReminders.RefreshAsync();
		_ = widget.RefreshAsync();
		_ = await timers.RestoreAsync().ConfigureAwait(false);
	}
	#endregion
}
