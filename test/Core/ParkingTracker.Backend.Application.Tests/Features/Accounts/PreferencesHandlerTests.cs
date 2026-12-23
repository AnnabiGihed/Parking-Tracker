using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.SavePreferences;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Queries.GetPreferences;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="SavePreferencesCommandHandler"/> and <see cref="GetPreferencesQueryHandler"/> with the ports
///              replaced (ADR-0044): a read with nothing stored answering no language, a first write creating the preferences, a
///              second write replacing the language, an unsupported code failing as a validation error without touching the store,
///              and an unknown account being an authentication failure.
/// </summary>
public sealed class PreferencesHandlerTests
{
	#region Fields
	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts = Substitute.For<IUserAccountRepository>();

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IAccountPreferencesRepository preferences = Substitute.For<IAccountPreferencesRepository>();

	/// <summary>
	/// The occupied spaces.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces = Substitute.For<IOccupiedSpaceClaims>();

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

	/// <summary>
	/// The account of the tests.
	/// </summary>
	private readonly UserAccount account;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="PreferencesHandlerTests"/> class.
	/// </summary>
	public PreferencesHandlerTests()
	{
		account = UserAccount.Create(SubjectHash.Create(new string('c', 64)).Value, clock.GetUtcNow());
		_ = accounts.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
	}
	#endregion

	#region Get Tests
	/// <summary>
	/// Verifies that an account with nothing stored gets a response without a language and not a not-found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_NothingStored_ShouldAnswerNullLanguage()
	{
		var result = await new GetPreferencesQueryHandler(accounts, preferences).Handle(new GetPreferencesQuery(account.Id.Value), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Language.Should().BeNull();
	}

	/// <summary>
	/// Verifies that the stored language is answered as its code.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_Stored_ShouldAnswerTheCode()
	{
		_ = preferences.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(AccountPreferences.Create(account.Id, AppLanguage.Dutch, new DateOnly(2026, 12, 9)));

		var result = await new GetPreferencesQueryHandler(accounts, preferences).Handle(new GetPreferencesQuery(account.Id.Value), CancellationToken.None);

		result.Value.Language.Should().Be("nl");
	}

	/// <summary>
	/// Verifies that an empty or unknown account is an authentication failure, so the token of an erased account stops working.
	/// </summary>
	/// <param name="known">Whether the account identifier is empty (false) or merely unknown (true).</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Get_UnknownAccount_ShouldFailAuthentication(bool known)
	{
		var accountId = known ? Guid.NewGuid() : Guid.Empty;

		var result = await new GetPreferencesQueryHandler(accounts, preferences).Handle(new GetPreferencesQuery(accountId), CancellationToken.None);

		result.Error.Should().Be(SessionErrors.AccountUnknown);
		result.ResultExceptionType.Should().Be(ResultExceptionType.AuthenticationRequired);
	}
	#endregion

	#region Save Tests
	/// <summary>
	/// Verifies that a first write creates the preferences with the language and the day, and saves once.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_FirstWrite_ShouldCreateThePreferences()
	{
		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, "fr"), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		await preferences.Received(1).AddAsync(Arg.Is<AccountPreferences>(stored => stored.Id == account.Id && stored.Language == AppLanguage.French && stored.UpdatedOn == new DateOnly(2026, 12, 10)), Arg.Any<CancellationToken>());
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a write over stored preferences replaces the language and does not add a second row.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_OverStoredPreferences_ShouldReplaceTheLanguage()
	{
		var stored = AccountPreferences.Create(account.Id, AppLanguage.English, new DateOnly(2026, 12, 1));
		_ = preferences.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(stored);

		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, " NL "), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		stored.Language.Should().Be(AppLanguage.Dutch);
		stored.UpdatedOn.Should().Be(new DateOnly(2026, 12, 10));
		await preferences.Received(1).UpdateAsync(stored, Arg.Any<CancellationToken>());
		await preferences.DidNotReceive().AddAsync(Arg.Any<AccountPreferences>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a language that is not offered fails as a validation error with the language code and stores nothing.
	/// </summary>
	/// <param name="language">The language to write.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("de")]
	[InlineData("")]
	[InlineData(null)]
	public async Task Save_UnsupportedLanguage_ShouldFailValidationAndStoreNothing(string? language)
	{
		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, language), CancellationToken.None);

		result.Error.Should().Be(AccountErrors.LanguageUnsupported);
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await preferences.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an empty or unknown account is an authentication failure and stores nothing.
	/// </summary>
	/// <param name="known">Whether the account identifier is merely unknown (true) or empty (false).</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Save_UnknownAccount_ShouldFailAuthentication(bool known)
	{
		var accountId = known ? Guid.NewGuid() : Guid.Empty;

		var result = await Handler().Handle(new SavePreferencesCommand(accountId, "fr"), CancellationToken.None);

		result.Error.Should().Be(SessionErrors.AccountUnknown);
		result.ResultExceptionType.Should().Be(ResultExceptionType.AuthenticationRequired);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a failed save is reported as it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_FailedSave_ShouldReportTheFailure()
	{
		var failure = new Error("Test.SaveFailed", "The save failed.");
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(failure, ResultExceptionType.Conflict)));

		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, "fr"), CancellationToken.None);

		result.Error.Should().Be(failure);
	}
	#endregion

	#region Consent Tests
	/// <summary>
	/// Verifies that an older phone, which sends no consent field, neither gives nor withdraws a consent that is stored.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_WithoutTheConsentFields_ShouldLeaveTheConsentAsItIs()
	{
		var stored = AccountPreferences.Create(account.Id, AppLanguage.English, new DateOnly(2026, 12, 1));
		stored.GiveAvailabilityConsent("v1", new DateOnly(2026, 12, 1));
		_ = preferences.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(stored);

		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, "nl"), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		stored.ShareAvailability.Should().BeTrue();
		stored.AvailabilityNoticeVersion.Should().Be("v1");
	}

	/// <summary>
	/// Verifies that switching the consent on stores the day and the notice version, also on a first write with nothing else.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_ConsentOnAFirstWrite_ShouldStoreTheDayAndTheVersion()
	{
		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, null, ShareAvailability: true, AvailabilityNoticeVersion: "v1"), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		await preferences.Received(1).AddAsync(Arg.Is<AccountPreferences>(stored => stored.ShareAvailability && stored.AvailabilityNoticeVersion == "v1" && stored.ShareAvailabilitySince == new DateOnly(2026, 12, 10)), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the choice to show the layer of recently freed spots is stored when sent, and that a write that does not send it leaves it
	/// as it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_AvailabilityLayer_ShouldStoreItOnlyWhenSent()
	{
		var stored = AccountPreferences.Create(account.Id, AppLanguage.English, new DateOnly(2026, 12, 1));
		_ = preferences.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(stored);

		var alone = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, null, ShowAvailabilityLayer: true), CancellationToken.None);
		var other = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, "nl"), CancellationToken.None);

		alone.IsSuccess.Should().BeTrue();
		other.IsSuccess.Should().BeTrue();
		stored.ShowAvailabilityLayer.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that withdrawing switches the consent off and keeps the day and the version.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_Withdrawal_ShouldKeepTheDayAndTheVersion()
	{
		var stored = AccountPreferences.Create(account.Id, AppLanguage.English, new DateOnly(2026, 12, 1));
		stored.GiveAvailabilityConsent("v1", new DateOnly(2026, 12, 2));
		_ = preferences.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(stored);

		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, null, ShareAvailability: false), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		stored.ShareAvailability.Should().BeFalse();
		stored.ShareAvailabilitySince.Should().Be(new DateOnly(2026, 12, 2));
		stored.AvailabilityNoticeVersion.Should().Be("v1");
	}

	/// <summary>
	/// Verifies that switching the consent on without a usable notice version is a validation failure and stores nothing.
	/// </summary>
	/// <param name="version">The version that was sent.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("123456789012345678901234567890123")]
	public async Task Save_ConsentWithoutAUsableVersion_ShouldFailValidation(string? version)
	{
		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, "fr", ShareAvailability: true, AvailabilityNoticeVersion: version), CancellationToken.None);

		result.Error.Should().Be(AccountErrors.AvailabilityNoticeInvalid);
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the stored consent is answered with its version and day, and that nothing stored answers off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Get_ShouldAnswerTheConsent()
	{
		var none = await new GetPreferencesQueryHandler(accounts, preferences).Handle(new GetPreferencesQuery(account.Id.Value), CancellationToken.None);
		var stored = AccountPreferences.Create(account.Id, AppLanguage.English, new DateOnly(2026, 12, 1));
		stored.GiveAvailabilityConsent("v1", new DateOnly(2026, 12, 2));
		_ = preferences.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(stored);
		var given = await new GetPreferencesQueryHandler(accounts, preferences).Handle(new GetPreferencesQuery(account.Id.Value), CancellationToken.None);

		none.Value.ShareAvailability.Should().BeFalse();
		given.Value.ShareAvailability.Should().BeTrue();
		given.Value.AvailabilityNoticeVersion.Should().Be("v1");
		given.Value.ShareAvailabilitySince.Should().Be(new DateOnly(2026, 12, 2));
	}
	#endregion

	#region Exact Space Tests
	/// <summary>
	/// Verifies that the consent to show the exact space is stored with its day and answered, and frees nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_ExactSpaceConsent_ShouldStoreTheDayAndTheVersion()
	{
		var stored = AccountPreferences.Create(account.Id, AppLanguage.English, new DateOnly(2026, 12, 1));
		_ = preferences.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(stored);

		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, null, ShareOccupiedSpace: true, OccupiedSpaceNoticeVersion: OccupiedSpaceRules.NoticeVersion), CancellationToken.None);
		var read = await new GetPreferencesQueryHandler(accounts, preferences).Handle(new GetPreferencesQuery(account.Id.Value), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		read.Value.ShareOccupiedSpace.Should().BeTrue();
		read.Value.OccupiedSpaceNoticeVersion.Should().Be(OccupiedSpaceRules.NoticeVersion);
		read.Value.ShareOccupiedSpaceSince.Should().Be(new DateOnly(2026, 12, 10));
		await spaces.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default);
	}

	/// <summary>
	/// Verifies that a consent to a notice that was never published is a validation failure and stores nothing.
	/// </summary>
	/// <param name="version">The version that was sent.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(null)]
	[InlineData("v1")]
	public async Task Save_ExactSpaceConsentWithAnotherNotice_ShouldFailValidation(string? version)
	{
		var result = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, null, ShareOccupiedSpace: true, OccupiedSpaceNoticeVersion: version), CancellationToken.None);

		result.Error.Should().Be(AccountErrors.OccupiedSpaceNoticeInvalid);
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that withdrawing the consent frees the space in the same save, and that another preference frees nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Save_ExactSpaceWithdrawal_ShouldFreeTheSpace()
	{
		var stored = AccountPreferences.Create(account.Id, AppLanguage.English, new DateOnly(2026, 12, 1));
		stored.GiveOccupiedSpaceConsent(OccupiedSpaceRules.NoticeVersion, new DateOnly(2026, 12, 2));
		_ = preferences.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(stored);

		_ = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, "nl"), CancellationToken.None);
		stored.ShareOccupiedSpace.Should().BeTrue();
		await spaces.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default);
		_ = await Handler().Handle(new SavePreferencesCommand(account.Id.Value, null, ShareOccupiedSpace: false), CancellationToken.None);

		stored.ShareOccupiedSpace.Should().BeFalse();
		await spaces.Received(1).ReleaseAsync(account.Id, Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the save handler over the replaced ports.
	/// </summary>
	/// <returns>The handler.</returns>
	private SavePreferencesCommandHandler Handler()
	{
		return new SavePreferencesCommandHandler(accounts, preferences, spaces, unitOfWork, clock);
	}
	#endregion
}
