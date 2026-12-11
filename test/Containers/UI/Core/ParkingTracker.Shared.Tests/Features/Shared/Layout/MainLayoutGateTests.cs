using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.Shared.Features.Shared.Layout;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.Shared.Tests.Features.Shared.Layout;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the gate of <see cref="MainLayout"/> (architecture 5.9): signed out shows the sign-in screen, signed in
///              shows the page, the session event swaps one for the other, the gate asks only the keystore (so an offline start with an
///              expired token still opens the app) and a minimum version above the app shows the update screen, also from the cached copy.
///              The update screen opens the release page.
/// </summary>
public sealed class MainLayoutGateTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// Renders the layout around a page.
	/// </summary>
	/// <returns>The rendered layout.</returns>
	private IRenderedComponent<MainLayout> RenderLayout()
	{
		return Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, builder => builder.AddMarkupContent(0, "<main>page</main>")));
	}
	#endregion

	#region Sign-In Gate Tests
	/// <summary>
	/// Verifies that without a session the sign-in screen is shown and the page is not, and that no configuration refresh is asked for.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SignedOut_ShouldShowTheSignInScreenOnly()
	{
		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(false);

		var cut = RenderLayout();

		await cut.WaitForAssertionAsync(() => cut.FindAll("#signInScreen").Should().HaveCount(1));
		cut.FindAll("main").Should().BeEmpty();
		cut.Find("#toast").Should().NotBeNull();
		await Config.DidNotReceive().RefreshAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that with a session the page is shown and the configuration is refreshed in the background.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SignedIn_ShouldShowThePageAndRefreshTheConfiguration()
	{
		var cut = RenderLayout();

		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));
		cut.FindAll("#signInScreen").Should().BeEmpty();
		await Config.Received(1).InitializeAsync(Arg.Any<CancellationToken>());
		await Config.Received(1).RefreshAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a start without a network and with an expired token still opens the app: the gate reads the keystore only.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_OfflineWithTokensKept_ShouldOpenTheAppWithoutCallingTheServer()
	{
		Network.IsOnline.Returns(false);

		var cut = RenderLayout();

		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));
		await Session.DidNotReceive().GetMeAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a keystore that cannot be read reads as signed out.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_WhenTheKeystoreCannotBeRead_ShouldShowTheSignInScreen()
	{
		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns<bool>(_ => throw new IOException("keystore"));

		var cut = RenderLayout();

		await cut.WaitForAssertionAsync(() => cut.FindAll("#signInScreen").Should().HaveCount(1));
	}

	/// <summary>
	/// Verifies that a refused refresh (the tokens are deleted and the event is raised) swaps the page for the sign-in screen, and that
	/// signing in again swaps it back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SessionChanged_ShouldSwapThePageAndTheSignInScreen()
	{
		var cut = RenderLayout();
		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));

		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(false);
		Tokens.SessionChanged += Raise.Event();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#signInScreen").Should().HaveCount(1));
		cut.FindAll("main").Should().BeEmpty();

		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(true);
		Tokens.SessionChanged += Raise.Event();
		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));
		cut.FindAll("#signInScreen").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the layout stops listening when it is disposed.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Dispose_ShouldStopListeningToTheSession()
	{
		var cut = RenderLayout();
		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));

		await DisposeComponentsAsync();

		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(false);
		var act = () => Tokens.SessionChanged += Raise.Event();
		act.Should().NotThrow();
	}
	#endregion

	#region Appearance Tests
	/// <summary>
	/// Verifies that the saved colour scheme is put on the page when the shell starts, and that a later change is applied too.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_WithSavedDarkChoice_ShouldApplyItToThePage_AndFollowLaterChanges()
	{
		Settings.GetAppearanceAsync().Returns(ParkingTracker.Domain.Features.Appearance.ValueObjects.AppearanceMode.Dark);

		var cut = RenderLayout();

		await cut.WaitForAssertionAsync(() => Appearance.Invocations["apply"].Should().ContainSingle().Which.Arguments.Should().Equal("dark"));
		await cut.InvokeAsync(() => Resolve<ParkingTracker.ViewModels.Features.Appearance.AppearanceViewModel>().SetModeAsync(ParkingTracker.Domain.Features.Appearance.ValueObjects.AppearanceMode.FollowPhone));
		await cut.WaitForAssertionAsync(() => Appearance.Invocations["apply"].Select(call => call.Arguments[0]).Should().Equal(new object?[] { "dark", null }));
		Received.InOrder(() =>
		{
			StatusBar.Apply(ParkingTracker.Domain.Features.Appearance.ValueObjects.AppearanceMode.Dark);
			StatusBar.Apply(ParkingTracker.Domain.Features.Appearance.ValueObjects.AppearanceMode.FollowPhone);
		});
	}
	#endregion

	#region Language Tests
	/// <summary>
	/// Verifies that the language of the app is put on the page when the shell starts, and that applying another language loads the page again,
	/// so that every screen reads its texts in the new language.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_WithSavedLanguage_ShouldSetItOnThePage_AndReloadWhenItIsApplied()
	{
		LanguageStore.ReadAsync().Returns(ParkingTracker.Domain.Features.Accounts.ValueObjects.AppLanguage.Dutch);

		var cut = RenderLayout();

		await cut.WaitForAssertionAsync(() => Appearance.Invocations["setLang"].Should().ContainSingle().Which.Arguments.Should().Equal("nl"));
		var navigation = Services.GetRequiredService<NavigationManager>();
		var reloaded = navigation.Uri;
		await cut.InvokeAsync(() => Resolve<ParkingTracker.ViewModels.Features.Language.LanguageViewModel>().ApplyLocallyAsync(ParkingTracker.Domain.Features.Accounts.ValueObjects.AppLanguage.French));

		await cut.WaitForAssertionAsync(() => ((Bunit.TestDoubles.BunitNavigationManager)navigation).History.Should().Contain(entry => entry.Options.ForceLoad && entry.Uri == reloaded));
	}
	#endregion

	#region Tab Tests
	/// <summary>
	/// Verifies that the tab shell returns to Here when the session changes, so that a new sign-in does not start on the tab left open.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SessionChanged_ShouldReturnTheShellToHere()
	{
		var cut = RenderLayout();
		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));
		var shell = Resolve<ParkingTracker.ViewModels.Features.Shell.ShellViewModel>();
		shell.Select(ParkingTracker.ViewModels.Features.Shell.AppTab.Account);

		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(false);
		Tokens.SessionChanged += Raise.Event();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#signInScreen").Should().HaveCount(1));

		shell.Current.Should().Be(ParkingTracker.ViewModels.Features.Shell.AppTab.Here);
	}
	#endregion

	#region First-Run Gate Tests
	/// <summary>
	/// Verifies that a signed-in user without a card who has not been through the flow sees it instead of the page, and the page after "I don't have a card".
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_FirstRun_ShouldShowTheFlowBeforeThePageUntilItEnds()
	{
		Settings.GetWelcomeSeenAsync().Returns(false);
		var cut = Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, builder => builder.AddMarkupContent(0, "<main>page</main>")));

		await cut.WaitForAssertionAsync(() => cut.FindAll("#firstRunScreen").Should().HaveCount(1));
		cut.FindAll("main").Should().BeEmpty();
		await cut.Find("#firstRunSkip").ClickAsync();
		await cut.Find("#firstRunNoCard").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));
		cut.FindAll("#firstRunScreen").Should().BeEmpty();
		_ = Settings.Received(1).SaveWelcomeSeenAsync();
	}

	/// <summary>
	/// Verifies that the flow is not shown to a user who saw the earlier welcome dialog.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_WelcomeAlreadySeen_ShouldGoStraightToThePage()
	{
		Settings.GetWelcomeSeenAsync().Returns(true);
		var cut = RenderLayout();

		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));
		cut.FindAll("#firstRunScreen").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the sign-in screen comes before the first-run flow.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_SignedOutFirstRun_ShouldShowTheSignInScreenFirst()
	{
		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(false);

		var cut = Render<MainLayout>(parameters => parameters.Add(layout => layout.Body, builder => builder.AddMarkupContent(0, "<main>page</main>")));

		await cut.WaitForAssertionAsync(() => cut.FindAll("#signInScreen").Should().HaveCount(1));
		cut.FindAll("#firstRunScreen").Should().BeEmpty();
	}
	#endregion

	#region Update Gate Tests
	/// <summary>
	/// Verifies that a minimum version above the app shows the update screen instead of the page, even with a session.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Render_WhenUpdateIsRequired_ShouldShowTheUpdateScreenOnly()
	{
		Config.IsUpdateRequired.Returns(true);

		var cut = RenderLayout();

		await cut.WaitForAssertionAsync(() => cut.FindAll("#updateRequiredScreen").Should().HaveCount(1));
		cut.FindAll("main, #signInScreen").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a refresh that raises a minimum above the app swaps the page for the update screen, and that one that lowers it again swaps back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ConfigChanged_ShouldSwapThePageAndTheUpdateScreen()
	{
		var cut = RenderLayout();
		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));

		Config.IsUpdateRequired.Returns(true);
		Config.Changed += Raise.Event();
		await cut.WaitForAssertionAsync(() => cut.FindAll("#updateRequiredScreen").Should().HaveCount(1));

		Config.IsUpdateRequired.Returns(false);
		Config.Changed += Raise.Event();
		await cut.WaitForAssertionAsync(() => cut.Find("main").TextContent.Should().Be("page"));
	}

	/// <summary>
	/// Verifies that the update screen says what to do and opens the latest release.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task UpdateScreen_Tap_ShouldOpenTheLatestRelease()
	{
		var cut = Render<UpdateRequiredScreen>();

		cut.Find("#updateRequiredText").TextContent.Should().Be(UpdateRequiredTexts.Message);
		await cut.Find("#updateRequiredButton").ClickAsync();

		await Launcher.Received(1).OpenAsync(new Uri("https://github.com/AnnabiGihed/Parking-Tracker/releases/latest"), Arg.Any<CancellationToken>());
	}
	#endregion
}
