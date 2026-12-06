using Bunit;
using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Shared.Features.Account.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;
using ParkingTracker.ViewModels.Features.Account;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Shared.Tests.Features.Account.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for <see cref="SignInScreen"/>: the reason for signing in, the button and its busy state, the message for a
///              failed sign-in, the Google Play services message and the link to the privacy notice.
/// </summary>
public sealed class SignInScreenTests : UiTestContext
{
	#region Render Tests
	/// <summary>
	/// Verifies that the screen explains why signing in is needed, offers the button and the privacy link and shows no error at first.
	/// </summary>
	[Fact]
	public void Render_ShouldShowTheReasonTheButtonAndThePrivacyLink()
	{
		Google.IsAvailable.Returns(true);

		var cut = Render<SignInScreen>();

		cut.Find("#signInReason").TextContent.Should().Be(SignInViewModel.ReasonText);
		cut.Find("#signInButton").TextContent.Should().Contain("Continue with Google");
		cut.Find("#signInPrivacy").TextContent.Should().Contain("Privacy notice");
		cut.FindAll("#signInError").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a phone without Google Play services is told so at once.
	/// </summary>
	[Fact]
	public void Render_WithoutPlayServices_ShouldSayThatAtOnce()
	{
		Google.IsAvailable.Returns(false);

		var cut = Render<SignInScreen>();

		cut.Find("#signInError").TextContent.Trim().Should().Be(SignInViewModel.PlayServicesText);
		cut.Find("#signInButton").TextContent.Should().Contain("Try again");
	}
	#endregion

	#region Action Tests
	/// <summary>
	/// Verifies that a tap signs in, and that a failure shows its message with a button to try again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignIn_Tap_WhenItFails_ShouldShowTheMessageAndOfferToTryAgain()
	{
		Google.IsAvailable.Returns(true);
		Session.SignInAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(AccountErrors.Network()));
		var cut = Render<SignInScreen>();

		await cut.Find("#signInButton").ClickAsync();

		await cut.WaitForAssertionAsync(() => cut.Find("#signInError").TextContent.Trim().Should().Be(SignInViewModel.NoNetworkText));
		cut.Find("#signInButton").TextContent.Should().Contain("Try again");
		await Session.Received(1).SignInAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the privacy link opens the public notice.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Privacy_Tap_ShouldOpenThePublicNotice()
	{
		var cut = Render<SignInScreen>();

		await cut.Find("#signInPrivacy").ClickAsync();

		await Launcher.Received(1).OpenAsync(new Uri(SignInViewModel.PrivacyNoticeUrl), Arg.Any<CancellationToken>());
	}
	#endregion
}
