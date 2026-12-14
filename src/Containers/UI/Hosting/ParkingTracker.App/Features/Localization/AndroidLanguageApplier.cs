using Microsoft.Maui.ApplicationModel;
using ParkingTracker.App.Features.ParkingDetection;
using ParkingTracker.Application.Features.ParkingDetection.Services;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Language;

namespace ParkingTracker.App.Features.Localization;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="ILanguageApplier"/> of the phone (ADR-0044, section 3): switches the cultures of the process, creates the
///              three notification channels again so that Android renames them in place (same ids, new names), shows the permanent notice again
///              when the background service runs, and plans the reminders of the saved timer again through <see cref="TimerRestorer"/>.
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
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AndroidLanguageApplier"/> class.
	/// </summary>
	/// <param name="timers">Plans the reminders of the saved timer again.</param>
	/// <param name="service">Tells whether the background service exists.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AndroidLanguageApplier(TimerRestorer timers, ParkingServiceState service)
	{
		ArgumentNullException.ThrowIfNull(timers);
		ArgumentNullException.ThrowIfNull(service);
		this.timers = timers;
		this.service = service;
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

		_ = await timers.RestoreAsync().ConfigureAwait(false);
	}
	#endregion
}
