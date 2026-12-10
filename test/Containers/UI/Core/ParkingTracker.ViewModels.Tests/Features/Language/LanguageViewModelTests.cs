using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="LanguageViewModel"/> (ADR-0044, sections 3 and 4): the language before a sign-in comes from the kept
///              copy or from the phone's list; an account without a language receives the phone's, a different language of the account wins and
///              is kept and applied, and a failure of the server changes nothing; a change in the sheet is written to the server first and a
///              failed or impossible write changes nothing and says why; the sheet opens and closes.
/// </summary>
public sealed class LanguageViewModelTests
{
	#region Test Infrastructure
	/// <summary>
	/// The copy of the language the phone keeps.
	/// </summary>
	private readonly ILanguageStore store = Substitute.For<ILanguageStore>();

	/// <summary>
	/// The preferences endpoint of the account.
	/// </summary>
	private readonly IPreferencesClient client = Substitute.For<IPreferencesClient>();

	/// <summary>
	/// What the phone does when the language changes.
	/// </summary>
	private readonly ILanguageApplier applier = Substitute.For<ILanguageApplier>();

	/// <summary>
	/// The languages of the phone.
	/// </summary>
	private readonly IPhoneLocales locales = Substitute.For<IPhoneLocales>();

	/// <summary>
	/// The connection status, online until a test says otherwise.
	/// </summary>
	private readonly INetworkStatus network = Substitute.For<INetworkStatus>();

	/// <summary>
	/// The owner check, verified until a test says otherwise.
	/// </summary>
	private readonly OwnerVerification verification = new();

	/// <summary>
	/// Builds the view model over the substitutes, with a phone that offers only English unless a test says otherwise.
	/// </summary>
	/// <returns>The view model.</returns>
	private LanguageViewModel Create()
	{
		network.IsOnline.Returns(true);
		locales.PreferredTags().Returns([]);
		verification.Verify("owner-hash");
		return new LanguageViewModel(store, client, applier, locales, network, verification, NullLogger<LanguageViewModel>.Instance);
	}

	/// <summary>
	/// Makes the server answer a read with a language.
	/// </summary>
	/// <param name="code">The language the account holds, or <see langword="null"/> for none.</param>
	private void ServerHolds(string? code)
	{
		client.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(new PreferencesDocument(code)));
		client.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
	}
	#endregion

	#region Load Tests
	/// <summary>
	/// Verifies that with nothing kept the language is the first one of the phone's list that the app offers.
	/// </summary>
	/// <param name="first">The first tag of the phone's list.</param>
	/// <param name="second">The second tag.</param>
	/// <param name="expected">The code expected.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("nl-BE", "en", "nl")]
	[InlineData("de-DE", "fr-FR", "fr")]
	[InlineData("de-DE", "es-ES", "en")]
	public async Task Load_NothingKept_ShouldUseTheFirstOfferedLanguageOfThePhone(string first, string second, string expected)
	{
		var viewModel = Create();
		locales.PreferredTags().Returns([first, second]);

		await viewModel.LoadAsync();

		viewModel.Current.Code.Should().Be(expected);
		await store.DidNotReceive().SaveAsync(Arg.Any<AppLanguage>());
	}

	/// <summary>
	/// Verifies that the kept language wins over the phone's list.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Load_LanguageKept_ShouldUseItAndName()
	{
		var viewModel = Create();
		locales.PreferredTags().Returns(["fr-FR"]);
		store.ReadAsync().Returns(AppLanguage.Dutch);

		await viewModel.LoadAsync();

		viewModel.Current.Should().Be(AppLanguage.Dutch);
		viewModel.CurrentName.Should().Be(LanguageTexts.NameDutch);
	}
	#endregion

	#region Sync Tests
	/// <summary>
	/// Verifies that an account without a language receives the one of the phone, which is then kept, without a reload.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Sync_ServerHoldsNone_ShouldSendTheLanguageOfThePhone()
	{
		var viewModel = Create();
		ServerHolds(null);
		var applied = 0;
		viewModel.LanguageApplied += (_, _) => applied++;

		await viewModel.SyncAsync();

		await client.Received(1).SaveAsync(Arg.Is<PreferencesDocument>(document => document.Language == "en"), Arg.Any<CancellationToken>());
		await store.Received(1).SaveAsync(AppLanguage.English);
		applied.Should().Be(0);
	}

	/// <summary>
	/// Verifies that a language of the account that differs from the phone's is kept and applied, and the page is told to load again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Sync_ServerLanguageDiffers_ShouldKeepAndApplyIt()
	{
		var viewModel = Create();
		ServerHolds("nl");
		var applied = 0;
		viewModel.LanguageApplied += (_, _) => applied++;

		await viewModel.SyncAsync();

		viewModel.Current.Should().Be(AppLanguage.Dutch);
		await store.Received(1).SaveAsync(AppLanguage.Dutch);
		await applier.Received(1).ApplyAsync(AppLanguage.Dutch);
		await client.DidNotReceive().SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>());
		applied.Should().Be(1);
	}

	/// <summary>
	/// Verifies that the same language on both sides changes nothing on the screen and repairs a missing kept copy.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Sync_ServerLanguageEqual_ShouldOnlyRepairTheKeptCopy()
	{
		var viewModel = Create();
		ServerHolds("en");
		var applied = 0;
		viewModel.LanguageApplied += (_, _) => applied++;

		await viewModel.SyncAsync();

		await store.Received(1).SaveAsync(AppLanguage.English);
		await applier.DidNotReceive().ApplyAsync(Arg.Any<AppLanguage>());
		applied.Should().Be(0);
	}

	/// <summary>
	/// Verifies that a server that cannot be read, or holds a value the app does not offer, leaves the phone as it is.
	/// </summary>
	/// <param name="failure"><see langword="true"/> for a failed call, <see langword="false"/> for an unknown language.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Sync_ServerFailsOrHoldsUnknown_ShouldChangeNothing(bool failure)
	{
		var viewModel = Create();
		if (failure)
		{
			client.GetAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<PreferencesDocument>(AccountErrors.Network()));
		}
		else
		{
			ServerHolds("de");
		}

		await viewModel.SyncAsync();

		viewModel.Current.Should().Be(AppLanguage.English);
		await store.DidNotReceive().SaveAsync(Arg.Any<AppLanguage>());
		await applier.DidNotReceive().ApplyAsync(Arg.Any<AppLanguage>());
		await client.DidNotReceive().SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that without a connection the server is not asked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Sync_Offline_ShouldNotCallTheServer()
	{
		var viewModel = Create();
		network.IsOnline.Returns(false);

		await viewModel.SyncAsync();

		await client.DidNotReceive().GetAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a sync started without waiting absorbs a failure of the server call, so that the caller is not broken by it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task RequestSync_ServerCallThrows_ShouldAbsorbTheFailure()
	{
		var viewModel = Create();
		client.GetAsync(Arg.Any<CancellationToken>()).Returns<Task<Result<PreferencesDocument>>>(_ => throw new InvalidOperationException("transport failed"));

		var act = () => viewModel.RequestSync(); // The failure is a synchronous throw, so the guard has run when RequestSync returns.

		act.Should().NotThrow();
		await client.Received(1).GetAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the server is not asked before the signed-in account is verified as the phone's owner, so that a session the server
	/// refuses is not ended by the language sync.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Sync_OwnerNotVerified_ShouldNotCallTheServer()
	{
		var viewModel = Create();
		verification.Clear();

		await viewModel.SyncAsync();

		await client.DidNotReceive().GetAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Choose Tests
	/// <summary>
	/// Verifies that a choice is written to the server first and only then kept and applied, and that the sheet closes and the page is told to
	/// load again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Choose_ServerStores_ShouldWriteFirstThenKeepApplyAndClose()
	{
		var viewModel = Create();
		ServerHolds("en");
		viewModel.Open();
		var applied = 0;
		viewModel.LanguageApplied += (_, _) => applied++;

		await viewModel.ChooseAsync(AppLanguage.French);

		Received.InOrder(() =>
		{
			_ = client.SaveAsync(Arg.Is<PreferencesDocument>(document => document.Language == "fr"), Arg.Any<CancellationToken>());
			_ = store.SaveAsync(AppLanguage.French);
			_ = applier.ApplyAsync(AppLanguage.French);
		});
		viewModel.Current.Should().Be(AppLanguage.French);
		viewModel.IsOpen.Should().BeFalse();
		viewModel.IsBusy.Should().BeFalse();
		viewModel.Error.Should().BeNull();
		applied.Should().Be(1);
	}

	/// <summary>
	/// Verifies that a write the server refuses changes nothing on the phone and says that the language could not be saved, and that a
	/// failed connection says that a connection is needed.
	/// </summary>
	/// <param name="code">The code of the failure.</param>
	/// <param name="expectOffline"><see langword="true"/> when the reason is the missing connection.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(AccountErrors.ServerCode, false)]
	[InlineData(AccountErrors.RefusedCode, false)]
	[InlineData(AccountErrors.NetworkCode, true)]
	public async Task Choose_WriteFails_ShouldChangeNothingAndSayWhy(string code, bool expectOffline)
	{
		var viewModel = Create();
		client.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error(code, "failure")));
		viewModel.Open();

		await viewModel.ChooseAsync(AppLanguage.Dutch);

		viewModel.Current.Should().Be(AppLanguage.English);
		viewModel.IsOpen.Should().BeTrue();
		viewModel.IsBusy.Should().BeFalse();
		viewModel.Error.Should().Be(expectOffline ? LanguageTexts.OfflineReason : LanguageTexts.SaveFailed);
		await store.DidNotReceive().SaveAsync(Arg.Any<AppLanguage>());
		await applier.DidNotReceive().ApplyAsync(Arg.Any<AppLanguage>());
	}

	/// <summary>
	/// Verifies that offline the choices are disabled, the server is not asked and the reason is shown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Choose_Offline_ShouldDisableTheChoicesAndNotCallTheServer()
	{
		var viewModel = Create();
		network.IsOnline.Returns(false);

		await viewModel.ChooseAsync(AppLanguage.Dutch);

		viewModel.CanChange.Should().BeFalse();
		viewModel.Error.Should().Be(LanguageViewModel.OfflineReason);
		await client.DidNotReceive().SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>());
		viewModel.Current.Should().Be(AppLanguage.English);
	}

	/// <summary>
	/// Verifies that choosing the language in use closes the sheet and calls nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Choose_CurrentLanguage_ShouldOnlyClose()
	{
		var viewModel = Create();
		viewModel.Open();

		await viewModel.ChooseAsync(AppLanguage.English);

		viewModel.IsOpen.Should().BeFalse();
		await client.DidNotReceive().SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>());
	}
	#endregion

	#region Disposal Tests
	/// <summary>
	/// Verifies that a handler of the event that disposes the view model, as the reload of the page does, breaks neither a choice nor a sync.
	/// </summary>
	/// <param name="viaChoice"><see langword="true"/> to change the language in the sheet, <see langword="false"/> to let a sync replace it.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task LanguageApplied_HandlerDisposesTheViewModel_ShouldNotThrow(bool viaChoice)
	{
		var viewModel = Create();
		ServerHolds("nl");
		var applied = 0;
		viewModel.LanguageApplied += (_, _) =>
		{
			applied++;
			viewModel.Dispose();
		};

		var act = () => viaChoice ? viewModel.ChooseAsync(AppLanguage.Dutch) : viewModel.SyncAsync();

		await act.Should().NotThrowAsync();
		applied.Should().Be(1);
	}
	#endregion

	#region Sheet Tests
	/// <summary>
	/// Verifies that opening the sheet forgets the reason of an earlier refusal, that closing it announces the change, and that the choices
	/// are the three offered languages, each named in its own language.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenAndClose_ShouldToggleTheSheetAndClearTheReason()
	{
		var viewModel = Create();
		network.IsOnline.Returns(false);
		await viewModel.ChooseAsync(AppLanguage.Dutch);
		var changes = 0;
		viewModel.Changed += (_, _) => changes++;

		viewModel.Open();
		viewModel.Close();

		viewModel.Error.Should().BeNull();
		viewModel.IsOpen.Should().BeFalse();
		changes.Should().Be(2);
		LanguageViewModel.Choices.Select(LanguageViewModel.NameOf).Should().Equal("English", "Français", "Nederlands");
	}

	/// <summary>
	/// Verifies that a language can be kept and applied without the server, as the emulator test does.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ApplyLocally_ShouldKeepApplyAndAnnounceWithoutTheServer()
	{
		var viewModel = Create();
		var applied = 0;
		viewModel.LanguageApplied += (_, _) => applied++;

		await viewModel.ApplyLocallyAsync(AppLanguage.Dutch);

		viewModel.Current.Should().Be(AppLanguage.Dutch);
		await store.Received(1).SaveAsync(AppLanguage.Dutch);
		await applier.Received(1).ApplyAsync(AppLanguage.Dutch);
		applied.Should().Be(1);
		await client.DidNotReceiveWithAnyArgs().SaveAsync(default!, default);
	}

	/// <summary>
	/// Verifies that missing arguments are rejected.
	/// </summary>
	[Fact]
	public void Constructor_NullArguments_ShouldThrowArgumentNullException()
	{
		var noStore = () => new LanguageViewModel(null!, client, applier, locales, network, verification, NullLogger<LanguageViewModel>.Instance); // null on purpose: proves the guard clause rejects it
		var noClient = () => new LanguageViewModel(store, null!, applier, locales, network, verification, NullLogger<LanguageViewModel>.Instance); // null on purpose: proves the guard clause rejects it
		var noApplier = () => new LanguageViewModel(store, client, null!, locales, network, verification, NullLogger<LanguageViewModel>.Instance); // null on purpose: proves the guard clause rejects it
		var noLocales = () => new LanguageViewModel(store, client, applier, null!, network, verification, NullLogger<LanguageViewModel>.Instance); // null on purpose: proves the guard clause rejects it
		var noNetwork = () => new LanguageViewModel(store, client, applier, locales, null!, verification, NullLogger<LanguageViewModel>.Instance); // null on purpose: proves the guard clause rejects it
		var noVerification = () => new LanguageViewModel(store, client, applier, locales, network, null!, NullLogger<LanguageViewModel>.Instance); // null on purpose: proves the guard clause rejects it
		var noLogger = () => new LanguageViewModel(store, client, applier, locales, network, verification, null!); // null on purpose: proves the guard clause rejects it

		noStore.Should().Throw<ArgumentNullException>();
		noClient.Should().Throw<ArgumentNullException>();
		noApplier.Should().Throw<ArgumentNullException>();
		noLocales.Should().Throw<ArgumentNullException>();
		noNetwork.Should().Throw<ArgumentNullException>();
		noVerification.Should().Throw<ArgumentNullException>();
		noLogger.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
