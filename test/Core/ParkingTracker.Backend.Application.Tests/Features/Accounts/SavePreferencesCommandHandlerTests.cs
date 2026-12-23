using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Commands.SavePreferences;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.Accounts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the failure paths of <see cref="SavePreferencesCommandHandler"/> (ADR-0043): two first writes of the same
///              account that meet at the primary key answer a conflict, which the controller sends as the conflict problem, and a write
///              for an account that no longer exists is an authentication failure.
/// </summary>
public sealed class SavePreferencesCommandHandlerTests
{
	#region Tests
	/// <summary>
	/// Verifies that a first write that loses the race for the primary key is the conflict that the unit of work reports.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhenAConcurrentFirstWriteWonThePrimaryKey_ShouldAnswerAConflict()
	{
		var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 11, 3, 0, 0, TimeSpan.Zero));
		var account = UserAccount.Create(SubjectHash.Create(new string('b', 64)).Value, clock.GetUtcNow());
		var accounts = Substitute.For<IUserAccountRepository>();
		_ = accounts.FindByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);
		var unitOfWork = Substitute.For<IUnitOfWork>();
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(new Error("Persistence.Database", "refused"), ResultExceptionType.Conflict)));
		var handler = new SavePreferencesCommandHandler(accounts, Substitute.For<IAccountPreferencesRepository>(), Substitute.For<IOccupiedSpaceClaims>(), unitOfWork, clock);

		var result = await handler.Handle(new SavePreferencesCommand(account.Id.Value, "fr"), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
	}

	/// <summary>
	/// Verifies that a write for an account that no longer exists is an authentication failure and saves nothing.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ForAnUnknownAccount_ShouldAnswerAnAuthenticationFailure()
	{
		var unitOfWork = Substitute.For<IUnitOfWork>();
		var handler = new SavePreferencesCommandHandler(Substitute.For<IUserAccountRepository>(), Substitute.For<IAccountPreferencesRepository>(), Substitute.For<IOccupiedSpaceClaims>(), unitOfWork, TimeProvider.System);

		var result = await handler.Handle(new SavePreferencesCommand(Guid.NewGuid(), "fr"), CancellationToken.None);

		result.ResultExceptionType.Should().Be(ResultExceptionType.AuthenticationRequired);
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a colour scheme or a navigation app that is not the exact name of a member, a number included, is refused with its
	/// own error before anything is read or saved.
	/// </summary>
	/// <param name="appearance">The colour scheme that was sent.</param>
	/// <param name="navigationApp">The navigation app that was sent.</param>
	/// <param name="expectedCode">The code of the error.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("Sepia", null, "Account.Appearance.Unsupported")]
	[InlineData("1", null, "Account.Appearance.Unsupported")]
	[InlineData("dark", null, "Account.Appearance.Unsupported")]
	[InlineData(null, "Maps", "Account.NavigationApp.Unsupported")]
	[InlineData(null, "0", "Account.NavigationApp.Unsupported")]
	public async Task Handle_WithAnUnsupportedName_ShouldRefuseWithItsOwnError(string? appearance, string? navigationApp, string expectedCode)
	{
		var accounts = Substitute.For<IUserAccountRepository>();
		var unitOfWork = Substitute.For<IUnitOfWork>();
		var handler = new SavePreferencesCommandHandler(accounts, Substitute.For<IAccountPreferencesRepository>(), Substitute.For<IOccupiedSpaceClaims>(), unitOfWork, TimeProvider.System);

		var result = await handler.Handle(new SavePreferencesCommand(Guid.NewGuid(), null, appearance, navigationApp), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Code.Should().Be(expectedCode);
		result.ResultExceptionType.Should().Be(ResultExceptionType.ValidationError);
		await accounts.DidNotReceive().FindByIdAsync(Arg.Any<UserAccountId>(), Arg.Any<CancellationToken>());
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a write that sends no field at all is refused as a language that is missing, and that a write of one other field
	/// is not refused for it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WithAnEmptyWrite_ShouldRefuseTheMissingLanguage()
	{
		var handler = new SavePreferencesCommandHandler(Substitute.For<IUserAccountRepository>(), Substitute.For<IAccountPreferencesRepository>(), Substitute.For<IOccupiedSpaceClaims>(), Substitute.For<IUnitOfWork>(), TimeProvider.System);

		var empty = await handler.Handle(new SavePreferencesCommand(Guid.NewGuid(), null), CancellationToken.None);
		var onlyAppearance = await handler.Handle(new SavePreferencesCommand(Guid.NewGuid(), null, "Dark"), CancellationToken.None);

		empty.Error.Code.Should().Be("Account.Language.Unsupported");
		onlyAppearance.ResultExceptionType.Should().Be(ResultExceptionType.AuthenticationRequired, "it got past the parsing and met an unknown account");
	}
	#endregion
}
