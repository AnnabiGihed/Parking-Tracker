using NSubstitute;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Shared.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.ViewModels.Features.Account;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Tests.Features.Account;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SignInViewModel"/>: what the sign-in screen says before and after an attempt, the message for each
///              reason a sign-in fails, the busy state and the link to the privacy notice.
/// </summary>
public sealed class SignInViewModelTests
{
	#region Test Infrastructure
	/// <summary>
	/// Gets the failures of a sign-in with the expected reason and a reader of the expected text; the text is read when the test runs, in the language of the test.
	/// </summary>
	public static TheoryData<string, SignInFailure, Func<string>> FailureMessages => new()
	{
		{ AccountErrors.UnavailableCode, SignInFailure.PlayServicesUnavailable, () => SignInViewModel.PlayServicesText },
		{ AccountErrors.NetworkCode, SignInFailure.NoNetwork, () => SignInViewModel.NoNetworkText },
		{ AccountErrors.CancelledCode, SignInFailure.Cancelled, () => SignInViewModel.CancelledText },
		{ AccountErrors.NoAccountCode, SignInFailure.NoGoogleAccount, () => SignInViewModel.NoGoogleAccountText },
		{ AccountErrors.RefusedCode, SignInFailure.Refused, () => SignInViewModel.RefusedText },
		{ AccountErrors.ServerCode, SignInFailure.Failed, () => SignInViewModel.FailedText },
		{ "Something.Else", SignInFailure.Failed, () => SignInViewModel.FailedText },
	};

	/// <summary>
	/// The account that signs in.
	/// </summary>
	private static readonly MeResponse Me = new(Guid.Parse("0f3c2a1b-8d4e-4f60-9a7b-123456789abc"), new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 17), 2);

	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : Everything a test needs: the sign-in view model, the account it shares its sign-in with, and the parts they work with.
	/// </summary>
	private sealed class Rig : IDisposable
	{
		#region Constructors
		/// <summary>
		/// Initializes a new instance of the <see cref="Rig"/> class.
		/// </summary>
		/// <param name="isGoogleAvailable">Whether Google Play services are available.</param>
		public Rig(bool isGoogleAvailable = true)
		{
			Google.IsAvailable.Returns(isGoogleAvailable);
			Client.SignInAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
			Launcher.OpenAsync(Arg.Any<Uri>(), Arg.Any<CancellationToken>()).Returns(true);
			Client.GetMeAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(Me));
			Client.SignOutAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
			Account = Ui.CreateAccount(Client, Google);
			ViewModel = new SignInViewModel(Account, Google, Launcher);
		}
		#endregion

		#region Properties
		/// <summary>
		/// Gets the shared parts of the view models.
		/// </summary>
		public UiFixture Ui { get; } = new();

		/// <summary>
		/// Gets the account whose sign-in the screen runs.
		/// </summary>
		public AccountViewModel Account { get; }

		/// <summary>
		/// Gets the session client.
		/// </summary>
		public ISessionClient Client { get; } = Substitute.For<ISessionClient>();

		/// <summary>
		/// Gets the Google sign-in.
		/// </summary>
		public IGoogleSignIn Google { get; } = Substitute.For<IGoogleSignIn>();

		/// <summary>
		/// Gets the link launcher.
		/// </summary>
		public ILinkLauncher Launcher { get; } = Substitute.For<ILinkLauncher>();

		/// <summary>
		/// Gets the view model under test.
		/// </summary>
		public SignInViewModel ViewModel { get; }
		#endregion

		#region IDisposable Implementation
		/// <inheritdoc />
		public void Dispose() => Ui.Dispose();
		#endregion
	}
	#endregion

	#region State Tests
	/// <summary>
	/// Verifies the screen before any attempt: no message and the plain button.
	/// </summary>
	[Fact]
	public void Initially_ShouldShowNoMessage()
	{
		using var rig = new Rig();

		rig.ViewModel.Failure.Should().Be(SignInFailure.None);
		rig.ViewModel.Message.Should().BeEmpty();
		rig.ViewModel.ButtonText.Should().Be("Continue with Google");
		rig.ViewModel.IsBusy.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a phone without Google Play services is told so before it tries.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Initially_WithoutPlayServices_ShouldSayThatBeforeAnyAttempt()
	{
		using var rig = new Rig(isGoogleAvailable: false);

		rig.ViewModel.Failure.Should().Be(SignInFailure.PlayServicesUnavailable);
		rig.ViewModel.Message.Should().Be(SignInViewModel.PlayServicesText);
		rig.ViewModel.ButtonText.Should().Be("Try again");

		await rig.ViewModel.SignInAsync();

		rig.ViewModel.Failure.Should().Be(SignInFailure.None);
	}

	/// <summary>
	/// Verifies that a successful sign-in leaves no message.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignInAsync_WhenItWorks_ShouldShowNoMessage()
	{
		using var rig = new Rig();

		await rig.ViewModel.SignInAsync();

		rig.ViewModel.Failure.Should().Be(SignInFailure.None);
		rig.ViewModel.IsBusy.Should().BeFalse();
		await rig.Client.Received(1).SignInAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies the message for each reason a sign-in fails, and that the button then offers to try again.
	/// </summary>
	/// <param name="code">The error code of the session client.</param>
	/// <param name="expected">The expected failure.</param>
	/// <param name="text">Reads the expected text, which depends on the language of the test.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[MemberData(nameof(FailureMessages))]
	public async Task SignInAsync_WhenItFails_ShouldShowTheMessageOfTheReason(string code, SignInFailure expected, Func<string> text)
	{
		using var rig = new Rig();
		rig.Client.SignInAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure(new Error(code, "x")));

		await rig.ViewModel.SignInAsync();

		rig.ViewModel.Failure.Should().Be(expected);
		rig.ViewModel.Message.Should().Be(text());
		rig.ViewModel.ButtonText.Should().Be("Try again");
	}

	/// <summary>
	/// Verifies that tokens that cannot be written to the secure storage read as a failure, not a crash.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignInAsync_WhenTheStorageFails_ShouldShowTheGeneralMessage()
	{
		using var rig = new Rig();
		rig.Client.SignInAsync(Arg.Any<CancellationToken>()).Returns<Result>(_ => throw new IOException("keystore"));

		await rig.ViewModel.SignInAsync();

		rig.ViewModel.Failure.Should().Be(SignInFailure.Failed);
		rig.ViewModel.IsBusy.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that the screen is busy during the attempt, that a second tap is ignored and that a change is announced at both ends.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SignInAsync_WhileRunning_ShouldBeBusyAndIgnoreASecondTap()
	{
		using var rig = new Rig();
		var gate = new TaskCompletionSource<Result>();
		rig.Client.SignInAsync(Arg.Any<CancellationToken>()).Returns(gate.Task);
		var changes = 0;
		rig.ViewModel.Changed += (_, _) => changes++;

		var first = rig.ViewModel.SignInAsync();
		var busy = rig.ViewModel.IsBusy;
		await rig.ViewModel.SignInAsync();
		gate.SetResult(Result.Success());
		await first;

		busy.Should().BeTrue();
		rig.ViewModel.IsBusy.Should().BeFalse();
		await rig.Client.Received(1).SignInAsync(Arg.Any<CancellationToken>());
		changes.Should().Be(2);
	}
	#endregion

	#region Link Tests
	/// <summary>
	/// Verifies that the privacy link opens the public notice, and that missing arguments are rejected.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task OpenPrivacyNoticeAsync_ShouldOpenThePublicNotice()
	{
		using var rig = new Rig();

		await rig.ViewModel.OpenPrivacyNoticeAsync();

		await rig.Launcher.Received(1).OpenAsync(new Uri(SignInViewModel.PrivacyNoticeUrl), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that missing arguments are rejected.
	/// </summary>
	[Fact]
	public void Constructor_WithAMissingArgument_ShouldThrow()
	{
		using var rig = new Rig();

		var noClient = () => new SignInViewModel(null!, rig.Google, rig.Launcher); // null on purpose: proves the guard clause rejects it
		var noGoogle = () => new SignInViewModel(rig.Account, null!, rig.Launcher); // null on purpose: proves the guard clause rejects it
		var noLauncher = () => new SignInViewModel(rig.Account, rig.Google, null!); // null on purpose: proves the guard clause rejects it

		noClient.Should().Throw<ArgumentNullException>();
		noGoogle.Should().Throw<ArgumentNullException>();
		noLauncher.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
