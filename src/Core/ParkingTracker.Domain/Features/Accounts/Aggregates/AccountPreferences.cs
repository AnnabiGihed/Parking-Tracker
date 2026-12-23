using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using Pivot.Framework.Domain.Primitives;

namespace ParkingTracker.Domain.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The preferences of one account, in plain columns because none of them is sensitive (ADR-0043, ADR-0044): the language
///              the app and the API answers use, the colour scheme, the navigation app and the map layers, and the record of the consent to
///              share spot availability (ADR-0045) and of the separate one to show the exact space of the car (ADR-0054): the switch, the day and the notice version. The server reads the language
///              on every request to answer in it, so the preferences are kept apart from the encrypted resources. A preference that was
///              never chosen is <see langword="null"/>. It shares the identifier of its account, so an account has at most one. Writes
///              are last-write-wins, field by field: there is no revision. The aggregate holds no clock, and dispatches no domain event.
/// </summary>
public sealed class AccountPreferences : LightweightAggregateRoot<UserAccountId>
{
	#region Constants
	/// <summary>
	/// The most characters of the version of the privacy notice a consent was given under; the handler, the column and the error texts all state this number.
	/// </summary>
	public const int MaximumNoticeVersionLength = 32;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the language the account chose, or <see langword="null"/> when it never chose one.
	/// </summary>
	public AppLanguage? Language { get; private set; }

	/// <summary>
	/// Gets the colour scheme the account chose, or <see langword="null"/> when it never chose one.
	/// </summary>
	public AppearanceMode? Appearance { get; private set; }

	/// <summary>
	/// Gets the navigation app the account chose, or <see langword="null"/> when it never chose one.
	/// </summary>
	public NavigationApp? NavigationApp { get; private set; }

	/// <summary>
	/// Gets the map layers the account switched on, or <see langword="null"/> when it never chose them.
	/// </summary>
	public LayerSettings? MapLayers { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the account consents to share when it parks and leaves (ADR-0045 section 4); <see langword="false"/> until it is switched on.
	/// </summary>
	public bool ShareAvailability { get; private set; }

	/// <summary>
	/// Gets the day the consent was last given, or <see langword="null"/> when it never was. Withdrawing keeps it, as the record of the consent.
	/// </summary>
	public DateOnly? ShareAvailabilitySince { get; private set; }

	/// <summary>
	/// Gets the version of the privacy notice the consent was given under, or <see langword="null"/> when it never was. Withdrawing keeps it.
	/// </summary>
	public string? AvailabilityNoticeVersion { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the account shows the layer of recently freed spots on its map; <see langword="false"/> until it is switched on.
	/// It is kept apart from <see cref="MapLayers"/>, whose columns can be <see langword="null"/> in rows written before the layer existed.
	/// </summary>
	public bool ShowAvailabilityLayer { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the account consents to show the exact space of its parked car to every signed-in user (ADR-0054); <see langword="false"/> until it is switched on.
	/// </summary>
	public bool ShareOccupiedSpace { get; private set; }

	/// <summary>
	/// Gets the day that consent was last given, or <see langword="null"/> when it never was. Withdrawing keeps it, as the record of the consent.
	/// </summary>
	public DateOnly? ShareOccupiedSpaceSince { get; private set; }

	/// <summary>
	/// Gets the version of the privacy notice that consent was given under, or <see langword="null"/> when it never was. Withdrawing keeps it.
	/// </summary>
	public string? OccupiedSpaceNoticeVersion { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the consent to show the exact space is given under a notice that describes the sharing as it is today; an older consent no longer counts.
	/// </summary>
	public bool HasCurrentOccupiedSpaceConsent => ShareOccupiedSpace && OccupiedSpaceRules.AcceptsNotice(OccupiedSpaceNoticeVersion);

	/// <summary>
	/// Gets the day of the last write, to the day.
	/// </summary>
	public DateOnly UpdatedOn { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AccountPreferences"/> class for the persistence layer.
	/// </summary>
	private AccountPreferences()
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="AccountPreferences"/> class.
	/// </summary>
	/// <param name="accountId">The account the preferences belong to.</param>
	/// <param name="language">The language the account chose.</param>
	/// <param name="today">The day of the write.</param>
	private AccountPreferences(UserAccountId accountId, AppLanguage? language, DateOnly today)
		: base(accountId)
	{
		Language = language;
		UpdatedOn = today;
	}
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the preferences of an account that has none, with nothing chosen yet.
	/// </summary>
	/// <param name="accountId">The account the preferences belong to.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>The empty preferences.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> is <see langword="null"/>.</exception>
	public static AccountPreferences CreateEmpty(UserAccountId accountId, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		return new AccountPreferences(accountId, null, today);
	}

	/// <summary>
	/// Creates the preferences of an account that has none.
	/// </summary>
	/// <param name="accountId">The account the preferences belong to.</param>
	/// <param name="language">The language the account chose.</param>
	/// <param name="today">The day of the write.</param>
	/// <returns>The preferences.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="accountId"/> or <paramref name="language"/> is <see langword="null"/>.</exception>
	public static AccountPreferences Create(UserAccountId accountId, AppLanguage language, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		ArgumentNullException.ThrowIfNull(language);
		return new AccountPreferences(accountId, language, today);
	}
	#endregion

	#region Domain Behaviours
	/// <summary>
	/// Replaces the language.
	/// </summary>
	/// <param name="language">The new language.</param>
	/// <param name="today">The day of the write.</param>
	/// <exception cref="ArgumentNullException"><paramref name="language"/> is <see langword="null"/>.</exception>
	public void ChangeLanguage(AppLanguage language, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(language);
		Language = language;
		UpdatedOn = today;
	}

	/// <summary>
	/// Replaces the colour scheme.
	/// </summary>
	/// <param name="appearance">The new colour scheme.</param>
	/// <param name="today">The day of the write.</param>
	public void ChangeAppearance(AppearanceMode appearance, DateOnly today)
	{
		Appearance = appearance;
		UpdatedOn = today;
	}

	/// <summary>
	/// Replaces the choice to show the layer of recently freed spots.
	/// </summary>
	/// <param name="show">Whether the layer is shown.</param>
	/// <param name="today">The day of the write.</param>
	public void ChangeAvailabilityLayer(bool show, DateOnly today)
	{
		ShowAvailabilityLayer = show;
		UpdatedOn = today;
	}

	/// <summary>
	/// Replaces the navigation app.
	/// </summary>
	/// <param name="navigationApp">The new navigation app.</param>
	/// <param name="today">The day of the write.</param>
	public void ChangeNavigationApp(NavigationApp navigationApp, DateOnly today)
	{
		NavigationApp = navigationApp;
		UpdatedOn = today;
	}

	/// <summary>
	/// Replaces the map layers.
	/// </summary>
	/// <param name="mapLayers">The new layer switches.</param>
	/// <param name="today">The day of the write.</param>
	/// <exception cref="ArgumentNullException"><paramref name="mapLayers"/> is <see langword="null"/>.</exception>
	public void ChangeMapLayers(LayerSettings mapLayers, DateOnly today)
	{
		ArgumentNullException.ThrowIfNull(mapLayers);
		MapLayers = mapLayers;
		UpdatedOn = today;
	}

	/// <summary>
	/// Gives the consent to share spot availability under a version of the notice. The day is kept while the same version stays
	/// consented to, and is today when the consent is new or the version changed.
	/// </summary>
	/// <param name="noticeVersion">The version of the privacy notice that was shown, already checked.</param>
	/// <param name="today">The day of the write.</param>
	/// <exception cref="ArgumentException"><paramref name="noticeVersion"/> is <see langword="null"/> or blank.</exception>
	public void GiveAvailabilityConsent(string noticeVersion, DateOnly today)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeVersion);
		var unchanged = ShareAvailability && string.Equals(AvailabilityNoticeVersion, noticeVersion, StringComparison.Ordinal);
		ShareAvailability = true;
		AvailabilityNoticeVersion = noticeVersion;
		ShareAvailabilitySince = unchanged ? ShareAvailabilitySince : today;
		UpdatedOn = today;
	}

	/// <summary>
	/// Withdraws the consent. The day and the version stay as the record of the last consent.
	/// </summary>
	/// <param name="today">The day of the write.</param>
	public void WithdrawAvailabilityConsent(DateOnly today)
	{
		ShareAvailability = false;
		UpdatedOn = today;
	}

	/// <summary>
	/// Gives the consent to show the exact space of the parked car under a version of the notice. The day is kept while the same version
	/// stays consented to, and is today when the consent is new or the version changed.
	/// </summary>
	/// <param name="noticeVersion">The version of the privacy notice that was shown, already checked.</param>
	/// <param name="today">The day of the write.</param>
	/// <exception cref="ArgumentException"><paramref name="noticeVersion"/> is <see langword="null"/> or blank.</exception>
	public void GiveOccupiedSpaceConsent(string noticeVersion, DateOnly today)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(noticeVersion);
		var unchanged = ShareOccupiedSpace && string.Equals(OccupiedSpaceNoticeVersion, noticeVersion, StringComparison.Ordinal);
		ShareOccupiedSpace = true;
		OccupiedSpaceNoticeVersion = noticeVersion;
		ShareOccupiedSpaceSince = unchanged ? ShareOccupiedSpaceSince : today;
		UpdatedOn = today;
	}

	/// <summary>
	/// Withdraws the consent to show the exact space. The day and the version stay as the record of the last consent.
	/// </summary>
	/// <param name="today">The day of the write.</param>
	public void WithdrawOccupiedSpaceConsent(DateOnly today)
	{
		ShareOccupiedSpace = false;
		UpdatedOn = today;
	}
	#endregion
}
