using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Domain.Features.Appearance.ValueObjects;
using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.Domain.Features.Navigation.ValueObjects;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Accounts.Commands.SavePreferences;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="SavePreferencesCommand"/> (ADR-0043, ADR-0044): reads each field that is present (the language
///              with <see cref="AppLanguage.Parse"/>, the colour scheme and the navigation app by the exact name of a member) and
///              stores it, creating the preferences of the account or replacing only the fields that were sent; the last write
///              wins. A write that sends nothing is refused with the language error, as a write without a language always was. The consent
///              to share spot availability (ADR-0045) is given with the version of the notice and withdrawn without one; a write that omits it leaves it as it is.
///              The consent to show the exact space (ADR-0054) needs a current version of the notice, and its withdrawal frees the space in the same transaction.
///              The values are checked here and not in a FluentValidation validator because the validation pipeline names its
///              failures after the property, and the answer must carry the code of <c>AccountErrors.LanguageUnsupported</c>. An
///              unknown account is an authentication failure. Two first writes that race both create the row; the loser fails the
///              save with a conflict, and the caller writes again.
/// </summary>
public sealed class SavePreferencesCommandHandler : ICommandHandler<SavePreferencesCommand>
{
	#region Fields
	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts;

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IAccountPreferencesRepository preferences;

	/// <summary>
	/// Frees the occupied space when its consent is withdrawn.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces;

	/// <summary>
	/// Saves the staged preferences.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SavePreferencesCommandHandler"/> class.
	/// </summary>
	/// <param name="accounts">The accounts.</param>
	/// <param name="preferences">The preferences.</param>
	/// <param name="spaces">Frees the occupied space when its consent is withdrawn.</param>
	/// <param name="unitOfWork">Saves the staged preferences.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public SavePreferencesCommandHandler(IUserAccountRepository accounts, IAccountPreferencesRepository preferences, IOccupiedSpaceClaims spaces, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.accounts = accounts;
		this.preferences = preferences;
		this.spaces = spaces;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(SavePreferencesCommand request, CancellationToken cancellationToken)
	{
		if (request.AccountId == Guid.Empty)
		{
			return Result.Failure(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var parsed = Parse(request);
		if (parsed.IsFailure)
		{
			return Result.Failure(parsed.Error, ResultExceptionType.ValidationError);
		}

		// Every write waits, not only a withdrawal: a write replaces the whole row, so one that read the consent before a withdrawal would put it back.
		using var entry = await spaces.EnterAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		var account = await accounts.FindByIdAsync(new UserAccountId(request.AccountId), cancellationToken).ConfigureAwait(false);
		if (account is null)
		{
			return Result.Failure(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
		await StageAsync(account.Id, parsed.Value, today, cancellationToken).ConfigureAwait(false);
		if (parsed.Value.SpaceConsent.Share is false)
		{
			await spaces.ReleaseAsync(account.Id, cancellationToken).ConfigureAwait(false);
		}

		return await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the fields of the command.
	/// </summary>
	/// <param name="request">The command.</param>
	/// <returns>The values that were sent, or the failure of the first one that is not offered.</returns>
	private static Result<ParsedPreferences> Parse(SavePreferencesCommand request)
	{
		var language = ParseLanguage(request);
		if (language.IsFailure)
		{
			return Result.Failure<ParsedPreferences>(language.Error);
		}

		var appearance = ParseName<AppearanceMode>(request.Appearance, AccountErrors.AppearanceUnsupported);
		if (appearance.IsFailure)
		{
			return Result.Failure<ParsedPreferences>(appearance.Error);
		}

		var navigationApp = ParseName<NavigationApp>(request.NavigationApp, AccountErrors.NavigationAppUnsupported);
		if (navigationApp.IsFailure)
		{
			return Result.Failure<ParsedPreferences>(navigationApp.Error);
		}

		var consent = ParseConsent(request);
		if (consent.IsFailure)
		{
			return Result.Failure<ParsedPreferences>(consent.Error);
		}

		var spaceConsent = ParseSpaceConsent(request);
		if (spaceConsent.IsFailure)
		{
			return Result.Failure<ParsedPreferences>(spaceConsent.Error);
		}

		var layers = request.MapLayers is { } sent ? new LayerSettings(sent.Streets, sent.Spaces, sent.Works, sent.CarParks, sent.Chargers) : null;
		return new ParsedPreferences(language.Value.Value, appearance.Value.Value, navigationApp.Value.Value, layers, consent.Value, request.ShowAvailabilityLayer, spaceConsent.Value);
	}

	/// <summary>
	/// Reads the language. A write that sends nothing at all is read as a language that is missing, so it is refused like before.
	/// </summary>
	/// <param name="request">The command.</param>
	/// <returns>The language, or <see langword="null"/> inside the success when none was sent next to other fields; the failure of a language that is not offered.</returns>
	private static Result<SentLanguage> ParseLanguage(SavePreferencesCommand request)
	{
		var nothingElse = request.Appearance is null && request.NavigationApp is null && request.MapLayers is null && request.ShareAvailability is null && request.ShowAvailabilityLayer is null && request.ShareOccupiedSpace is null;
		if (request.Language is null && !nothingElse)
		{
			return new SentLanguage(null);
		}

		var parsed = AppLanguage.Parse(request.Language);
		return parsed.IsFailure ? Result.Failure<SentLanguage>(parsed.Error) : new SentLanguage(parsed.Value);
	}

	/// <summary>
	/// Reads the consent to share spot availability: switching it on needs the version of the notice that was shown.
	/// </summary>
	/// <param name="request">The command.</param>
	/// <returns>The consent that was sent (nothing when the field was not sent), or the failure of a switch-on without a usable notice version.</returns>
	private static Result<SentConsent> ParseConsent(SavePreferencesCommand request)
	{
		if (request.ShareAvailability is not true)
		{
			return new SentConsent(request.ShareAvailability, null);
		}

		var version = request.AvailabilityNoticeVersion;
		return string.IsNullOrWhiteSpace(version) || version.Length > AccountPreferences.MaximumNoticeVersionLength
			? Result.Failure<SentConsent>(AccountErrors.AvailabilityNoticeInvalid)
			: new SentConsent(true, version);
	}

	/// <summary>
	/// Reads the consent to show the exact space: switching it on needs a version of the notice that describes the sharing as it is today.
	/// </summary>
	/// <param name="request">The command.</param>
	/// <returns>The consent that was sent (nothing when the field was not sent), or the failure of a switch-on under another notice.</returns>
	private static Result<SentConsent> ParseSpaceConsent(SavePreferencesCommand request)
	{
		if (request.ShareOccupiedSpace is not true)
		{
			return new SentConsent(request.ShareOccupiedSpace, null);
		}

		return OccupiedSpaceRules.AcceptsNotice(request.OccupiedSpaceNoticeVersion)
			? new SentConsent(true, request.OccupiedSpaceNoticeVersion)
			: Result.Failure<SentConsent>(AccountErrors.OccupiedSpaceNoticeInvalid);
	}

	/// <summary>
	/// Reads a field that names a member of an enumeration, once.
	/// </summary>
	/// <typeparam name="TEnum">The enumeration.</typeparam>
	/// <param name="text">The text that was sent, or <see langword="null"/> when the field was not sent.</param>
	/// <param name="unsupported">The error of a name that is not a member.</param>
	/// <returns>The member, or <see langword="null"/> inside the success when the field was not sent; the error otherwise.</returns>
	private static Result<Sent<TEnum>> ParseName<TEnum>(string? text, Error unsupported)
		where TEnum : struct, Enum
	{
		if (text is null)
		{
			return new Sent<TEnum>(null);
		}

		return TryParseName(text, out TEnum value) ? new Sent<TEnum>(value) : Result.Failure<Sent<TEnum>>(unsupported);
	}

	/// <summary>
	/// Reads the exact name of a member of an enumeration; a number or another spelling is refused.
	/// </summary>
	/// <typeparam name="TEnum">The enumeration.</typeparam>
	/// <param name="text">The text.</param>
	/// <param name="value">The member that the text names.</param>
	/// <returns><see langword="true"/> when the text is exactly the name of a member.</returns>
	private static bool TryParseName<TEnum>(string text, out TEnum value)
		where TEnum : struct, Enum
	{
		value = default;
		return Array.Exists(Enum.GetNames<TEnum>(), name => string.Equals(name, text, StringComparison.Ordinal)) && Enum.TryParse(text, out value);
	}

	/// <summary>
	/// Gives or withdraws the consent to share spot availability when the write sent it.
	/// </summary>
	/// <param name="row">The preferences being written.</param>
	/// <param name="consent">The consent that was sent.</param>
	/// <param name="today">The day of the write.</param>
	private static void ApplyConsent(AccountPreferences row, SentConsent consent, DateOnly today)
	{
		if (consent.Share is true && consent.NoticeVersion is { } version)
		{
			row.GiveAvailabilityConsent(version, today);
		}
		else if (consent.Share is false)
		{
			row.WithdrawAvailabilityConsent(today);
		}
	}

	/// <summary>
	/// Gives or withdraws the consent to show the exact space when the write sent it.
	/// </summary>
	/// <param name="row">The preferences being written.</param>
	/// <param name="consent">The consent that was sent.</param>
	/// <param name="today">The day of the write.</param>
	private static void ApplySpaceConsent(AccountPreferences row, SentConsent consent, DateOnly today)
	{
		if (consent.Share is true && consent.NoticeVersion is { } version)
		{
			row.GiveOccupiedSpaceConsent(version, today);
		}
		else if (consent.Share is false)
		{
			row.WithdrawOccupiedSpaceConsent(today);
		}
	}

	/// <summary>
	/// Stages the preferences that were sent: a replacement of the stored fields, or the first preferences of the account.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="parsed">The values that were sent.</param>
	/// <param name="today">The day of the write.</param>
	/// <param name="cancellationToken">Cancels the write.</param>
	/// <returns>A task that completes when the change is staged.</returns>
	private async Task StageAsync(UserAccountId accountId, ParsedPreferences parsed, DateOnly today, CancellationToken cancellationToken)
	{
		var existing = await preferences.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		var row = existing ?? AccountPreferences.CreateEmpty(accountId, today);
		if (parsed.Language is not null)
		{
			row.ChangeLanguage(parsed.Language, today);
		}

		if (parsed.Appearance is { } appearance)
		{
			row.ChangeAppearance(appearance, today);
		}

		if (parsed.NavigationApp is { } navigationApp)
		{
			row.ChangeNavigationApp(navigationApp, today);
		}

		if (parsed.MapLayers is not null)
		{
			row.ChangeMapLayers(parsed.MapLayers, today);
		}

		ApplyConsent(row, parsed.Consent, today);
		ApplySpaceConsent(row, parsed.SpaceConsent, today);
		if (parsed.ShowAvailabilityLayer is { } show)
		{
			row.ChangeAvailabilityLayer(show, today);
		}

		if (existing is null)
		{
			await preferences.AddAsync(row, cancellationToken).ConfigureAwait(false);
			return;
		}

		await preferences.UpdateAsync(row, cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The preference values of a write after they were read: each is <see langword="null"/> when it was not sent.
	/// </summary>
	/// <param name="Language">The language.</param>
	/// <param name="Appearance">The colour scheme.</param>
	/// <param name="NavigationApp">The navigation app.</param>
	/// <param name="MapLayers">The map layers.</param>
	/// <param name="Consent">The consent to share spot availability.</param>
	/// <param name="ShowAvailabilityLayer">Whether the layer of recently freed spots is shown, or <see langword="null"/> when it was not sent.</param>
	/// <param name="SpaceConsent">The consent to show the exact space of the car.</param>
	private sealed record ParsedPreferences(AppLanguage? Language, AppearanceMode? Appearance, NavigationApp? NavigationApp, LayerSettings? MapLayers, SentConsent Consent, bool? ShowAvailabilityLayer, SentConsent SpaceConsent);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One of the two sharing consents of a write: <see langword="null"/> when it was not sent (a <see cref="Result"/> cannot carry <see langword="null"/>).
	/// </summary>
	/// <param name="Share">Whether to give or withdraw the consent, or <see langword="null"/> to leave it.</param>
	/// <param name="NoticeVersion">The version of the notice shown, set when the consent is given.</param>
	private sealed record SentConsent(bool? Share, string? NoticeVersion);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : An enumeration value that was sent, or nothing when the field was not sent (a <see cref="Result"/> cannot carry
	///              <see langword="null"/>).
	/// </summary>
	/// <typeparam name="TValue">The enumeration.</typeparam>
	/// <param name="Value">The value, or <see langword="null"/> when the field was not sent.</param>
	private sealed record Sent<TValue>(TValue? Value)
		where TValue : struct;

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The language that was sent, or nothing when the field was not sent (a <see cref="Result"/> cannot carry <see langword="null"/>).
	/// </summary>
	/// <param name="Value">The language, or <see langword="null"/> when the field was not sent.</param>
	private sealed record SentLanguage(AppLanguage? Value);
	#endregion
}
