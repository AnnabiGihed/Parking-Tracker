using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.CreateSignInChallenge;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Queries.GetMe;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="CreateSignInChallengeCommandHandler"/> and <see cref="GetMeQueryHandler"/> with the ports
///              replaced: the issued challenge or its failure, and the account read with its active session count, an
///              unknown or empty identifier being an authentication failure.
/// </summary>
public sealed class CreateAndGetMeHandlerTests
{
	#region Fields
	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 11, 20, 10, 0, 0, TimeSpan.Zero));
	#endregion

	#region Challenge Tests
	/// <summary>
	/// Verifies that the handler returns the challenge the verifier issued.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CreateChallenge_Issued_ShouldReturnItsNonceAndExpiry()
	{
		var issued = new IssuedSignInChallenge("the-nonce", clock.GetUtcNow().AddMinutes(5));
		var google = Substitute.For<IGoogleSignInVerifier>();
		_ = google.CreateChallengeAsync(Arg.Any<CancellationToken>()).Returns(Result.Success(issued));

		var result = await new CreateSignInChallengeCommandHandler(google).Handle(new CreateSignInChallengeCommand(), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Should().Be(new CreateSignInChallengeResponse(issued.Nonce, issued.ExpiresAt));
	}

	/// <summary>
	/// Verifies that a challenge that could not be reserved is a failure with the error and the type of the verifier.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task CreateChallenge_NotReserved_ShouldPassTheFailureOn()
	{
		var error = new Error("Google.ChallengeUnavailable", "refused");
		var google = Substitute.For<IGoogleSignInVerifier>();
		_ = google.CreateChallengeAsync(Arg.Any<CancellationToken>()).Returns(Result.Failure<IssuedSignInChallenge>(error, ResultExceptionType.Conflict));

		var result = await new CreateSignInChallengeCommandHandler(google).Handle(new CreateSignInChallengeCommand(), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(error);
		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
	}
	#endregion

	#region Me Tests
	/// <summary>
	/// Verifies that the account is read with its dates and the number of devices still signed in.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetMe_KnownAccount_ShouldReturnItsDatesAndActiveSessions()
	{
		var account = UserAccount.Create(SubjectHash.Create(new string('b', 64)).Value, clock.GetUtcNow());
		_ = account.StartSession(RefreshTokenHash.Create(new string('1', 64)).Value, clock.GetUtcNow(), adminSession: false);
		_ = account.StartSession(RefreshTokenHash.Create(new string('2', 64)).Value, clock.GetUtcNow(), adminSession: false);
		var accounts = Substitute.For<IUserAccountRepository>();
		_ = accounts.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
		var handler = new GetMeQueryHandler(accounts, clock);

		var result = await handler.Handle(new GetMeQuery(account.Id.Value), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Should().Be(new GetMeResponse(account.Id.Value, new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 20), 2));
	}

	/// <summary>
	/// Verifies that a revoked family and a rotated token are not counted as devices signed in.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task GetMe_RevokedAndRotatedSessions_ShouldNotBeCounted()
	{
		var account = UserAccount.Create(SubjectHash.Create(new string('b', 64)).Value, clock.GetUtcNow());
		var revoked = account.StartSession(RefreshTokenHash.Create(new string('1', 64)).Value, clock.GetUtcNow(), adminSession: false);
		_ = account.StartSession(RefreshTokenHash.Create(new string('2', 64)).Value, clock.GetUtcNow(), adminSession: false);
		_ = account.Rotate(RefreshTokenHash.Create(new string('2', 64)).Value, RefreshTokenHash.Create(new string('3', 64)).Value, clock.GetUtcNow());
		_ = account.EndFamily(revoked.FamilyId);
		var accounts = Substitute.For<IUserAccountRepository>();
		_ = accounts.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);

		var result = await new GetMeQueryHandler(accounts, clock).Handle(new GetMeQuery(account.Id.Value), CancellationToken.None);

		result.Value.ActiveSessionCount.Should().Be(1, "only the live token of the family that was not signed out counts");
	}

	/// <summary>
	/// Verifies that an account that does not exist, and the empty identifier, are authentication failures, so the old access token
	/// of an erased account stops working.
	/// </summary>
	/// <param name="empty">Whether the identifier is the empty one.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GetMe_UnknownAccount_ShouldFailAsAuthenticationRequired(bool empty)
	{
		var accounts = Substitute.For<IUserAccountRepository>();
		var handler = new GetMeQueryHandler(accounts, clock);

		var result = await handler.Handle(new GetMeQuery(empty ? Guid.Empty : Guid.NewGuid()), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(SessionErrors.AccountUnknown);
		result.ResultExceptionType.Should().Be(ResultExceptionType.AuthenticationRequired);
	}
	#endregion
}
