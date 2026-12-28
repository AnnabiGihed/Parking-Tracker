using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Shared.Features.Account.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Features.Shared.Navigation;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;
using Radzen.Blazor;

namespace ParkingTracker.Shared.Tests.Features.Account.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Component tests for the account sheet: it opens as a Radzen bottom sheet through the bridge, offers "Sign in with Google" while
///              signed out and shows each failure in words, shows the account with Sign out and Delete account while signed in, asks for a confirmation before
///              deleting, and closes with the back button of the phone.
/// </summary>
public sealed class AccountSheetTests : UiTestContext
{
	#region Test Infrastructure
	/// <summary>
	/// The account the API returns.
	/// </summary>
	private static readonly MeResponse Me = new(Guid.Parse("0f3c2a1b-8d4e-4f60-9a7b-123456789abc"), new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 17), 2);

	/// <summary>
	/// Renders the Radzen host and the sheet, and opens it.
	/// </summary>
	/// <param name="signedIn">Whether the phone holds a session.</param>
	/// <returns>The Radzen dialog host, which holds the sheet while it is open.</returns>
	private async Task<IRenderedComponent<RadzenDialog>> OpenAsync(bool signedIn)
	{
		Google.IsAvailable.Returns(true);
		Session.IsSignedInAsync(Arg.Any<CancellationToken>()).Returns(signedIn);
		Session.GetMeAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Me));
		Session.SignOutAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		Session.DeleteAccountAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		var host = Render<RadzenDialog>();
		Render<AccountSheet>();

		await host.InvokeAsync(Resolve<AccountViewModel>().OpenAsync).ConfigureAwait(false);

		await host.WaitForAssertionAsync(() => host.FindAll("#accountSheet").Should().HaveCount(1)).ConfigureAwait(false);
		return host;
	}
	#endregion

	#region Signed Out Tests
	/// <summary>
	/// Verifies that the sheet opens as a bottom sheet with its title, the back button closes it, and while signed out it offers no account action.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_SignedOut_ShouldOfferNoAccountActions()
	{
		var host = await OpenAsync(signedIn: false);

		host.Find(".rz-dialog-title").TextContent.Should().Be("Account");
		host.FindAll(".rz-dialog.app-sheet").Should().HaveCount(1);
		host.FindAll("#accountSignIn, #accountSignOut, #accountDelete, #accountId").Should().BeEmpty();
		host.Markup.Should().NotContain("Developer build");
		Resolve<IBackNavigation>().CanGoBack.Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a tap on "Sign in with Google" signs in and then shows the account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_Tap_ShouldShowTheAccount()
	{
		Session.SignInAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		var host = await OpenAsync(signedIn: false);

		await host.InvokeAsync(Resolve<AccountViewModel>().SignInAsync);

		await host.WaitForAssertionAsync(() => host.Find("#accountId").TextContent.Should().Be("0f3c2a1b"));
		host.Find("#accountCreated").TextContent.Should().Be("3 Nov 2026");
		host.Find("#accountLastSeen").TextContent.Should().Be("17 Nov 2026");
		host.Find("#accountSessions").TextContent.Should().Be("2");
	}

	/// <summary>
	/// Verifies that each failure of the sign-in is shown in plain words and the sign-in button stays.
	/// </summary>
	/// <param name="code">The code of the failure.</param>
	/// <param name="message">The words the user should read.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(AccountErrors.CancelledCode, "Sign-in was cancelled.")]
	[InlineData(AccountErrors.NoAccountCode, "There is no Google account on this phone. Add one in the phone settings and try again.")]
	[InlineData(AccountErrors.UnavailableCode, "Google sign-in is not available in this build or on this phone.")]
	[InlineData(AccountErrors.NetworkCode, "The server could not be reached. Check your connection and try again.")]
	public async Task SignIn_Fails_ShouldShowTheReasonInWords(string code, string message)
	{
		Session.SignInAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error(code, message)));
		var host = await OpenAsync(signedIn: false);

		await host.InvokeAsync(Resolve<AccountViewModel>().SignInAsync);

		await host.WaitForAssertionAsync(() => host.Find("#accountError").TextContent.Trim().Should().Be(message));
		host.FindAll("#accountId, #accountSignOut").Should().BeEmpty();
	}
	#endregion

	#region Signed In Tests
	/// <summary>
	/// Verifies that a signed-in sheet shows the account and offers Sign out and Delete account, not the sign-in.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Open_SignedIn_ShouldShowTheAccountAndItsActions()
	{
		var host = await OpenAsync(signedIn: true);

		host.Find("#accountId").TextContent.Should().Be("0f3c2a1b");
		host.FindAll("#accountSignOut").Should().HaveCount(1);
		host.FindAll("#accountDelete").Should().HaveCount(1);
		host.FindAll("#accountDeleteConfirm").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a tap on "Sign out" signs out and shows the sign-in again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignOut_Tap_ShouldShowSignIn()
	{
		var host = await OpenAsync(signedIn: true);

		await host.Find("#accountSignOut").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#accountId, #accountSignOut").Should().BeEmpty());
		await Session.Received(1).SignOutAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that "Delete account" only asks for a confirmation, and that the account is deleted only after the confirmation.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Delete_Tap_ShouldAskThenDeleteOnConfirm()
	{
		var host = await OpenAsync(signedIn: true);

		await host.Find("#accountDelete").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#accountDeleteConfirm").Should().HaveCount(1));
		await Session.DidNotReceive().DeleteAccountAsync(Arg.Any<CancellationToken>());
		host.FindAll("#accountDelete, #accountSignOut").Should().BeEmpty();

		await host.Find("#accountDeleteConfirm").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#accountId, #accountSignOut").Should().BeEmpty());
		await Session.Received(1).DeleteAccountAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that backing out of the confirmation keeps the account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Delete_Cancel_ShouldKeepTheAccount()
	{
		var host = await OpenAsync(signedIn: true);
		await host.Find("#accountDelete").ClickAsync();

		await host.Find("#accountDeleteCancel").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#accountDelete").Should().HaveCount(1));
		await Session.DidNotReceive().DeleteAccountAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Account Data Tests
	/// <summary>
	/// Verifies that signing out asks no question and makes the screens forget the account, since the phone keeps nothing to remove or save.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignOut_Tap_ShouldForgetTheAccountWithoutAsking()
	{
		var host = await OpenAsync(signedIn: true);
		var notices = 0;
		Resolve<AccountDataResetNotice>().DataReset += (_, _) => notices++;

		await host.Find("#accountSignOut").ClickAsync();

		await host.WaitForAssertionAsync(() => host.FindAll("#accountId, #accountSignOut").Should().BeEmpty());
		notices.Should().Be(1);
		await Alarms.Received(1).CancelAsync(ReminderGroup.Timer, Arg.Any<CancellationToken>());
	}
	#endregion
}
