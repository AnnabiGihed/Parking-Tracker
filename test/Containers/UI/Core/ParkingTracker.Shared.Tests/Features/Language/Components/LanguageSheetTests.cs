using Bunit;
using NSubstitute;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Shared.Features.Language.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Language;
using ParkingTracker.ViewModels.Resources;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Shared.Tests.Features.Language.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the language sheet: three radio choices (English, Français, Nederlands) with the current one checked, a
///              choice that is written to the account first and then closes the sheet, the choices disabled with the reason while the phone is
///              offline, and the reason shown while the sheet stays open when the account refuses the write.
/// </summary>
public sealed class LanguageSheetTests : UiTestContext
{
	#region Sheet Tests
	/// <summary>
	/// Verifies that the sheet offers the three languages, each in its own language, and checks the current one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_Default_ShouldOfferThreeLanguagesWithTheCurrentChecked()
	{
		var host = RenderInDialogHost<LanguageSheet>();

		await host.InvokeAsync(() => Resolve<LanguageViewModel>().Open());

		await host.WaitForAssertionAsync(() => host.FindAll("#languageChoices [role=radio]").Should().HaveCount(3));
		host.Find(".rz-dialog-title").TextContent.Should().Be(LanguageTexts.Title);
		host.FindAll("#languageChoices .choice-text").Select(text => text.TextContent).Should().Equal("English", "Français", "Nederlands");
		host.Find("[role=radio][aria-checked=true]").GetAttribute("data-language").Should().Be("en");
		host.FindAll("#languageChoices [disabled]").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that choosing Dutch writes it to the account, applies it, checks it and closes the sheet.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Choose_Dutch_ShouldWriteToTheAccountApplyAndCloseTheSheet()
	{
		var host = RenderInDialogHost<LanguageSheet>();
		await host.InvokeAsync(() => Resolve<LanguageViewModel>().Open());
		await host.WaitForAssertionAsync(() => host.FindAll("#languageChoices").Should().ContainSingle());

		await host.Find("[data-language=nl]").ClickAsync();

		await Preferences.Received(1).SaveAsync(Arg.Is<PreferencesDocument>(document => document.Language == "nl"), Arg.Any<CancellationToken>());
		await LanguageApplier.Received(1).ApplyAsync(AppLanguage.Dutch);
		Resolve<LanguageViewModel>().Current.Should().Be(AppLanguage.Dutch);
		await host.WaitForAssertionAsync(() => host.FindAll("#languageChoices").Should().BeEmpty());
		Resolve<LanguageViewModel>().IsOpen.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that offline the choices are disabled and the reason is shown.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_Offline_ShouldDisableTheChoicesAndSayWhy()
	{
		Network.IsOnline.Returns(false);
		var host = RenderInDialogHost<LanguageSheet>();

		await host.InvokeAsync(() => Resolve<LanguageViewModel>().Open());

		await host.WaitForAssertionAsync(() => host.FindAll("#languageChoices [role=radio][disabled]").Should().HaveCount(3));
		host.Find("#languageOffline").TextContent.Should().Be(LanguageTexts.OfflineReason);
	}

	/// <summary>
	/// Verifies that a write the account refuses keeps the sheet open, changes nothing and shows the reason.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Choose_WriteFails_ShouldKeepTheSheetOpenWithTheReason()
	{
		Preferences.SaveAsync(Arg.Any<PreferencesDocument>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error("Account.Server", "failure")));
		var host = RenderInDialogHost<LanguageSheet>();
		await host.InvokeAsync(() => Resolve<LanguageViewModel>().Open());
		await host.WaitForAssertionAsync(() => host.FindAll("#languageChoices").Should().ContainSingle());

		await host.Find("[data-language=fr]").ClickAsync();

		await host.WaitForAssertionAsync(() => host.Find("#languageError").TextContent.Should().Be(LanguageTexts.SaveFailed));
		host.Find("[role=radio][aria-checked=true]").GetAttribute("data-language").Should().Be("en");
		await LanguageApplier.DidNotReceive().ApplyAsync(Arg.Any<AppLanguage>());
	}
	#endregion
}
