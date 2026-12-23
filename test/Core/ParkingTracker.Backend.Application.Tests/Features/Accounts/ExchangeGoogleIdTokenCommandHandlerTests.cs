using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.ExchangeGoogleIdToken;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="ExchangeGoogleIdTokenCommandHandler"/> with the ports replaced: the order of the steps (the
///              token is verified, which consumes its nonce, before an account is read or saved), what is stored (hashes only), the
///              reuse of an account, and that every refusal is the same authentication failure that logs a reason code and never the
///              token or the subject.
/// </summary>
public sealed class ExchangeGoogleIdTokenCommandHandlerTests
{
	#region Constants
	/// <summary>
	/// The token the tests send.
	/// </summary>
	private const string IdToken = "eyJ.the-id-token.signature";

	/// <summary>
	/// The Google subject of the token.
	/// </summary>
	private const string Subject = "google-subject-42";

	/// <summary>
	/// The client the ID token was issued to.
	/// </summary>
	private const string Audience = "phone-client";

	/// <summary>
	/// The subject hash the hasher answers.
	/// </summary>
	private static readonly string SubjectHashText = new('a', 64);
	#endregion

	#region Fields
	/// <summary>
	/// The verifier of the token and its nonce.
	/// </summary>
	private readonly IGoogleSignInVerifier google = Substitute.For<IGoogleSignInVerifier>();

	/// <summary>
	/// The subject hasher.
	/// </summary>
	private readonly ISubjectHasher hasher = Substitute.For<ISubjectHasher>();

	/// <summary>
	/// The accounts.
	/// </summary>
	private readonly IUserAccountRepository accounts = Substitute.For<IUserAccountRepository>();

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

	/// <summary>
	/// The access token issuer.
	/// </summary>
	private readonly IAccessTokenIssuer issuer = Substitute.For<IAccessTokenIssuer>();

	/// <summary>
	/// The policy that decides whether a sign-in is an admin session.
	/// </summary>
	private readonly IAdminSessionPolicy adminPolicy = Substitute.For<IAdminSessionPolicy>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ListLogger<ExchangeGoogleIdTokenCommandHandler> logger = new();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ExchangeGoogleIdTokenCommandHandlerTests"/> class with ports that let a sign-in succeed.
	/// </summary>
	public ExchangeGoogleIdTokenCommandHandlerTests()
	{
		_ = google.VerifyAsync(IdToken, Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success(new GoogleIdentity(Subject, Audience))));
		_ = hasher.Hash(Subject).Returns(SubjectHashText);
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
		_ = issuer.Issue(Arg.Any<UserAccountId>(), Arg.Any<Guid>(), Arg.Any<bool>(), Arg.Any<DateTimeOffset>()).Returns(call => new IssuedAccessToken("the-access-token", call.Arg<DateTimeOffset>().AddMinutes(15)));
	}
	#endregion

	#region Success Tests
	/// <summary>
	/// Verifies that a first sign-in adds an account with one session, stores only the hash of the refresh token, saves once and
	/// returns the tokens.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_NewSubject_ShouldAddTheAccountWithOneSessionAndReturnTheTokens()
	{
		UserAccount? added = null;
		await accounts.AddAsync(Arg.Do<UserAccount>(account => added = account), Arg.Any<CancellationToken>());

		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.AccessToken.Should().Be("the-access-token");
		result.Value.AccessTokenExpiresAt.Should().Be(clock.GetUtcNow().AddMinutes(15));
		result.Value.RefreshToken.Should().MatchRegex("^[A-Za-z0-9_-]{43}$");
		added!.SubjectHash.Value.Should().Be(SubjectHashText);
		added.Sessions.Should().ContainSingle().Which.TokenHash.Value.Should().Be(RandomToken.Hash(result.Value.RefreshToken));
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
		logger.Lines.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a known subject gets its account back with a second session and no second account.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_KnownSubject_ShouldStartAnotherSessionOnTheSameAccount()
	{
		var existing = UserAccount.Create(SubjectHash.Create(SubjectHashText).Value, clock.GetUtcNow());
		_ = accounts.FindBySubjectHashAsync(Arg.Is<SubjectHash>(hash => hash.Value == SubjectHashText), Arg.Any<CancellationToken>()).Returns(existing);

		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		existing.Sessions.Should().ContainSingle();
		await accounts.DidNotReceive().AddAsync(Arg.Any<UserAccount>(), Arg.Any<CancellationToken>());
		issuer.Received(1).Issue(existing.Id, existing.Sessions.Single().FamilyId, false, Arg.Any<DateTimeOffset>());
	}

	/// <summary>
	/// Verifies that the policy decides the flag: the session stores it, the policy is asked with the audience of the ID token, and
	/// the issuer is told.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_PolicySaysAdminSession_ShouldStoreTheFlagAndTellTheIssuer()
	{
		_ = adminPolicy.IsAdminSession(Arg.Is<SubjectHash>(hash => hash.Value == SubjectHashText), Audience).Returns(true);
		UserAccount? added = null;
		await accounts.AddAsync(Arg.Do<UserAccount>(account => added = account), Arg.Any<CancellationToken>());

		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		added!.Sessions.Should().ContainSingle().Which.AdminSession.Should().BeTrue();
		issuer.Received(1).Issue(added.Id, added.Sessions.Single().FamilyId, true, Arg.Any<DateTimeOffset>());
	}

	/// <summary>
	/// Verifies the race of two first sign-ins of one subject: when the save of the new account is refused, the handler discards
	/// the staged account, reads the account that won, starts its session there, saves once more and succeeds.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_FirstSignInLosesTheRace_ShouldStartTheSessionOnTheWinnersAccount()
	{
		var winner = UserAccount.Create(SubjectHash.Create(SubjectHashText).Value, clock.GetUtcNow());
		_ = accounts.FindBySubjectHashAsync(Arg.Any<SubjectHash>(), Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<UserAccount?>(null), Task.FromResult<UserAccount?>(winner));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromResult(Result.Failure(new Error("Persistence.Database", "unique"), ResultExceptionType.Conflict)), Task.FromResult(Result.Success()));

		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		winner.Sessions.Should().ContainSingle();
		await accounts.Received(1).DeleteAsync(Arg.Any<UserAccount>(), Arg.Any<CancellationToken>());
		await unitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
		issuer.Received(1).Issue(winner.Id, winner.Sessions.Single().FamilyId, false, Arg.Any<DateTimeOffset>());
	}

	/// <summary>
	/// Verifies that the second chance is taken once: when the retry on the winner fails as well, the handler gives the generic
	/// failure and does not loop.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_RetryOnTheWinnerFails_ShouldFailGenericallyAfterTwoSaves()
	{
		var winner = UserAccount.Create(SubjectHash.Create(SubjectHashText).Value, clock.GetUtcNow());
		_ = accounts.FindBySubjectHashAsync(Arg.Any<SubjectHash>(), Arg.Any<CancellationToken>())
			.Returns(Task.FromResult<UserAccount?>(null), Task.FromResult<UserAccount?>(winner));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
			.Returns(Task.FromResult(Result.Failure(new Error("Persistence.Database", "refused"), ResultExceptionType.Conflict)));

		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		AssertGenericFailure(result, SignInFailureReason.SaveFailed);
		await unitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the token is verified, which consumes its nonce, before the account is read or saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShouldVerifyTheTokenBeforeTheAccountIsReadOrSaved()
	{
		_ = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		Received.InOrder(() =>
		{
			_ = google.VerifyAsync(IdToken, Arg.Any<CancellationToken>());
			_ = accounts.FindBySubjectHashAsync(Arg.Any<SubjectHash>(), Arg.Any<CancellationToken>());
			_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
		});
	}
	#endregion

	#region Refusal Tests
	/// <summary>
	/// Verifies that a token the verifier refuses gives the generic failure, touches no account and issues nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_VerifierRefuses_ShouldFailGenericallyAndSaveNothing()
	{
		_ = google.VerifyAsync(IdToken, Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure<GoogleIdentity>(new Error("Google.SignInRefused", "refused"), ResultExceptionType.AuthenticationRequired)));

		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		AssertGenericFailure(result, SignInFailureReason.TokenRefused);
		await accounts.DidNotReceiveWithAnyArgs().FindBySubjectHashAsync(default!, default);
		issuer.DidNotReceiveWithAnyArgs().Issue(default!, Guid.Empty, default, default);
		await unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
	}

	/// <summary>
	/// Verifies that a failed save gives the generic failure, discards the staged account and issues no token.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_SaveFails_ShouldFailGenericallyAndIssueNothing()
	{
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(new Error("Persistence.Database", "refused"), ResultExceptionType.Conflict)));

		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		AssertGenericFailure(result, SignInFailureReason.SaveFailed);
		await accounts.Received(1).DeleteAsync(Arg.Any<UserAccount>(), Arg.Any<CancellationToken>());
		issuer.DidNotReceiveWithAnyArgs().Issue(default!, Guid.Empty, default, default);
	}

	/// <summary>
	/// Verifies that a hasher that returns something that is not a hash gives the generic failure, and nothing is saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_HasherReturnsAMalformedHash_ShouldFailGenerically()
	{
		_ = hasher.Hash(Subject).Returns("not-a-hash");

		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(IdToken), CancellationToken.None);

		AssertGenericFailure(result, SignInFailureReason.HashInvalid);
		await unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
	}

	/// <summary>
	/// Verifies that a blank token and a token longer than any ID token are refused without calling the verifier.
	/// </summary>
	/// <param name="token">The token text.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(null)]
	public async Task Handle_BlankToken_ShouldFailGenericallyWithoutVerifying(string? token)
	{
		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(token!), CancellationToken.None);

		AssertGenericFailure(result, SignInFailureReason.TokenMissing);
		await google.DidNotReceiveWithAnyArgs().VerifyAsync(default!, default);
	}

	/// <summary>
	/// Verifies that a token over the maximum length is refused unread.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_OversizedToken_ShouldFailGenericallyWithoutVerifying()
	{
		var result = await Handler().Handle(new ExchangeGoogleIdTokenCommand(new string('a', ExchangeGoogleIdTokenCommandHandler.MaximumTokenLength + 1)), CancellationToken.None);

		AssertGenericFailure(result, SignInFailureReason.TokenMissing);
		await google.DidNotReceiveWithAnyArgs().VerifyAsync(default!, default);
	}
	#endregion

	#region Constructor Tests
	/// <summary>
	/// Verifies that a missing dependency is rejected when the handler is built.
	/// </summary>
	[Fact]
	public void Constructor_NullDependency_ShouldThrow()
	{
		var act = () => new ExchangeGoogleIdTokenCommandHandler(google, hasher, accounts, unitOfWork, issuer, adminPolicy, clock, null!); // null on purpose: proves the guard clause rejects it

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the handler over the substitutes.
	/// </summary>
	/// <returns>The handler.</returns>
	private ExchangeGoogleIdTokenCommandHandler Handler()
	{
		return new ExchangeGoogleIdTokenCommandHandler(google, hasher, accounts, unitOfWork, issuer, adminPolicy, clock, logger);
	}

	/// <summary>
	/// Checks that a result is the one generic authentication failure, and that the log holds the reason code and no secret.
	/// </summary>
	/// <param name="result">The result.</param>
	/// <param name="reason">The reason code expected in the log.</param>
	private void AssertGenericFailure(Result<ExchangeGoogleIdTokenResponse> result, string reason)
	{
		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(SessionErrors.SignInFailed);
		result.ResultExceptionType.Should().Be(ResultExceptionType.AuthenticationRequired);
		logger.Lines.Should().ContainSingle().Which.Should().Be($"Warning: Sign-in refused: {reason}");
		logger.Lines.Should().NotContain(line => line.Contains(IdToken, StringComparison.Ordinal) || line.Contains(Subject, StringComparison.Ordinal));
	}
	#endregion
}
