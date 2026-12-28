using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Queries.GetCarAnswer;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the answer of a shared car (ADR-0058): who gets one, that the car is not held while the decision is made,
///              and that an answer counts only for the car as it still is.
/// </summary>
public sealed class GetCarAnswerQueryHandlerTests
{
	#region Fields
	/// <summary>
	/// The owner.
	/// </summary>
	private readonly UserAccountId owner = UserAccountId.New();

	/// <summary>
	/// The second person.
	/// </summary>
	private readonly UserAccountId member = UserAccountId.New();

	/// <summary>
	/// The shares.
	/// </summary>
	private readonly ICarShareRepository shares = Substitute.For<ICarShareRepository>();

	/// <summary>
	/// The parked cars.
	/// </summary>
	private readonly IAccountResourceRepository<AccountParkingSession> rows = Substitute.For<IAccountResourceRepository<AccountParkingSession>>();

	/// <summary>
	/// The engine.
	/// </summary>
	private readonly IPublishedDecisionEngine engine = Substitute.For<IPublishedDecisionEngine>();

	/// <summary>
	/// What the stored payload decrypts to.
	/// </summary>
	private ParkingSessionDocument session = new(new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero), 50.85, 4.35, 80, null, null, null);

	/// <summary>
	/// The gates of cars that are held now.
	/// </summary>
	private int held;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetCarAnswerQueryHandlerTests"/> class with a joined share and a parked car.
	/// </summary>
	public GetCarAnswerQueryHandlerTests()
	{
		var now = DateTimeOffset.UtcNow;
		var share = CarShare.Offer(owner, ShareCodeHash.Create(new string('a', 64)).Value, now);
		share.Join(member, CarShare.RevisionBaseStep, now).IsSuccess.Should().BeTrue();
		shares.ReadByParticipantAsync(Arg.Any<UserAccountId>(), Arg.Any<CancellationToken>()).Returns(share);
		var encrypted = EncryptedProfile.Create("00000001", new byte[64]).Value;
		var row = AccountParkingSession.Create(owner, EncryptedAccountResource.DocumentSchemaVersion, encrypted, new DateOnly(2026, 12, 28)).Value;
		rows.ReadByIdAsync(owner, Arg.Any<CancellationToken>()).Returns(row);
		engine.DecideAsync(Arg.Any<CardDocument?>(), Arg.Any<GeoPoint>(), Arg.Any<double?>(), Arg.Any<CancellationToken>())
			.Returns(Result.Success(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.PayZone))));
	}
	#endregion

	#region Answer Tests
	/// <summary>
	/// Verifies that the member gets an answer for the stored position, with the accuracy the planner uses, and that the car is not
	/// held while the decision is made.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_Member_ShouldDecideWithoutHoldingTheCar()
	{
		var heldWhileDeciding = -1;
		engine.DecideAsync(Arg.Any<CardDocument?>(), Arg.Any<GeoPoint>(), Arg.Any<double?>(), Arg.Any<CancellationToken>()).Returns(_ =>
		{
			heldWhileDeciding = held;
			return Result.Success(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.PayZone)));
		});

		var result = await HandleAsync(member);

		result.Value.ParkedAt.Should().Be(session.ParkedAt);
		result.Value.Verdict.Should().Be("Pay");
		heldWhileDeciding.Should().Be(0);
		await engine.Received(1).DecideAsync(null, new GeoPoint(50.85, 4.35), 25, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a car that moves while the decision is made is decided again, so that the answer is of the car as it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_CarChangedWhileDeciding_ShouldDecideAgain()
	{
		var calls = 0;
		engine.DecideAsync(Arg.Any<CardDocument?>(), Arg.Any<GeoPoint>(), Arg.Any<double?>(), Arg.Any<CancellationToken>()).Returns(_ =>
		{
			if (++calls == 1)
			{
				session = session with { ParkedAt = session.ParkedAt.AddHours(1), Latitude = 50.86 };
				var encrypted = EncryptedProfile.Create("00000001", new byte[64]).Value;
				var row = AccountParkingSession.Create(owner, EncryptedAccountResource.DocumentSchemaVersion, encrypted, new DateOnly(2026, 12, 28)).Value;
				row.Replace(EncryptedAccountResource.DocumentSchemaVersion, encrypted, new DateOnly(2026, 12, 28)).IsSuccess.Should().BeTrue();
				rows.ReadByIdAsync(owner, Arg.Any<CancellationToken>()).Returns(row);
			}

			return Result.Success(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.PayZone)));
		});

		var result = await HandleAsync(member);

		calls.Should().Be(2);
		result.Value.ParkedAt.Should().Be(session.ParkedAt);
	}

	/// <summary>
	/// Verifies that a car that changes at every decision is given up after the allowed attempts.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_CarKeepsChanging_ShouldGiveUp()
	{
		var calls = 0;
		engine.DecideAsync(Arg.Any<CardDocument?>(), Arg.Any<GeoPoint>(), Arg.Any<double?>(), Arg.Any<CancellationToken>()).Returns(_ =>
		{
			calls++;
			var encrypted = EncryptedProfile.Create("00000001", new byte[64]).Value;
			var row = AccountParkingSession.Create(owner, EncryptedAccountResource.DocumentSchemaVersion, encrypted, new DateOnly(2026, 12, 28)).Value;
			for (var change = 0; change < calls; change++)
			{
				row.Replace(EncryptedAccountResource.DocumentSchemaVersion, encrypted, new DateOnly(2026, 12, 28)).IsSuccess.Should().BeTrue();
			}

			rows.ReadByIdAsync(owner, Arg.Any<CancellationToken>()).Returns(row);
			return Result.Success(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.FreeZone)));
		});

		var result = await HandleAsync(member);

		result.Error.Should().Be(CarShareErrors.AnswerUnavailable);
		calls.Should().Be(GetCarAnswerQueryHandler.MaxAttempts).And.Be(3);
	}

	/// <summary>
	/// Verifies that a share that ends while the decision is made gives no answer.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ShareEndedWhileDeciding_ShouldAnswerNotMember()
	{
		engine.DecideAsync(Arg.Any<CardDocument?>(), Arg.Any<GeoPoint>(), Arg.Any<double?>(), Arg.Any<CancellationToken>()).Returns(_ =>
		{
			shares.ReadByParticipantAsync(Arg.Any<UserAccountId>(), Arg.Any<CancellationToken>()).Returns((CarShare?)null);
			return Result.Success(SpotDecision.Create(Verdict.Free, DecisionReason.Of(ReasonCode.FreeZone)));
		});

		var result = await HandleAsync(member);

		result.Error.Should().Be(CarShareErrors.NotMember);
	}

	/// <summary>
	/// Verifies that the owner gets no answer and nothing is decided.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_Owner_ShouldAnswerNotMember()
	{
		var result = await HandleAsync(owner);

		result.Error.Should().Be(CarShareErrors.NotMember);
		result.ResultExceptionType.Should().Be(ResultExceptionType.NotFound);
		await engine.DidNotReceiveWithAnyArgs().DecideAsync(default, default!, default, default);
	}

	/// <summary>
	/// Verifies that without a parked car there is nothing to answer for, and that a decision that cannot be made is passed on.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_NoCarOrNoDecision_ShouldFail()
	{
		engine.DecideAsync(Arg.Any<CardDocument?>(), Arg.Any<GeoPoint>(), Arg.Any<double?>(), Arg.Any<CancellationToken>())
			.Returns(Result.Failure<SpotDecision>(CarShareErrors.AnswerUnavailable));
		var unavailable = await HandleAsync(member);
		rows.ReadByIdAsync(owner, Arg.Any<CancellationToken>()).Returns((AccountParkingSession?)null);
		var noCar = await HandleAsync(member);

		unavailable.Error.Should().Be(CarShareErrors.AnswerUnavailable);
		noCar.Error.Should().Be(AccountResourceErrors.SessionNotFound);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Runs the handler for an account.
	/// </summary>
	/// <param name="account">The account.</param>
	/// <returns>The result.</returns>
	private Task<Result<Contracts.Features.CarSharing.CarAnswerResponse>> HandleAsync(UserAccountId account)
	{
		var settings = Substitute.For<ICarSharingSettings>();
		settings.Enabled.Returns(true);
		var spaces = Substitute.For<IOccupiedSpaceClaims>();
		spaces.EnterAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ =>
		{
			held++;
			var entry = Substitute.For<IDisposable>();
			entry.When(value => value.Dispose()).Do(_ => held--);
			return entry;
		});
		var cipher = Substitute.For<IAccountResourceCipher>();
		cipher.Decrypt(Arg.Any<string>(), Arg.Any<UserAccountId>(), Arg.Any<long>(), Arg.Any<int>(), Arg.Any<EncryptedProfile>())
			.Returns(_ => Result.Success(JsonSerializer.SerializeToUtf8Bytes(session, JsonSerializerOptions.Web)));
		var handler = new GetCarAnswerQueryHandler(
			new CarSessionAccess(new CarAccessResolver(shares, settings), spaces),
			Store(rows, cipher),
			Store(Substitute.For<IAccountResourceRepository<AccountCard>>(), cipher),
			engine,
			TimeProvider.System);
		return handler.Handle(new GetCarAnswerQuery(account.Value), CancellationToken.None);
	}

	/// <summary>
	/// Builds a store over rows.
	/// </summary>
	/// <typeparam name="TResource">The resource.</typeparam>
	/// <param name="stored">The rows.</param>
	/// <param name="cipher">The cipher.</param>
	/// <returns>The store.</returns>
	private static ResourceStore<TResource> Store<TResource>(IAccountResourceRepository<TResource> stored, IAccountResourceCipher cipher)
		where TResource : EncryptedAccountResource, IEncryptedAccountResource<TResource>
	{
		return new ResourceStore<TResource>(Substitute.For<IUserAccountRepository>(), stored, cipher, Substitute.For<IUnitOfWork>(), TimeProvider.System, NullLogger<ResourceStore<TResource>>.Instance);
	}
	#endregion
}
