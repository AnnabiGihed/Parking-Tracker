using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.ChangeParkingTimer;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.DeleteParkingSession;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.SaveParkingSession;
using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Queries.GetParkingSession;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the access to a shared car (ADR-0058): who works on which car, and that a share that ends while a
///              write waits for the car's gate refuses the write, so that nothing reaches the former owner's car.
/// </summary>
public sealed class CarSessionAccessTests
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
	/// The setting, on.
	/// </summary>
	private readonly ICarSharingSettings settings = Substitute.For<ICarSharingSettings>();

	/// <summary>
	/// The gate of the cars.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces = Substitute.For<IOccupiedSpaceClaims>();

	/// <summary>
	/// The entry of a car's gate.
	/// </summary>
	private readonly IDisposable entry = Substitute.For<IDisposable>();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarSessionAccessTests"/> class with a joined share.
	/// </summary>
	public CarSessionAccessTests()
	{
		settings.Enabled.Returns(true);
		spaces.EnterAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(entry);
		shares.ReadByParticipantAsync(Arg.Any<UserAccountId>(), Arg.Any<CancellationToken>()).Returns(Joined());
	}
	#endregion

	#region Access Tests
	/// <summary>
	/// Verifies that a member works on the owner's car, with revisions raised by the base, and takes the owner's gate.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Enter_Member_ShouldHoldTheOwnersCar()
	{
		using var held = (await Access().EnterAsync(member.Value, CancellationToken.None)).Value;

		held.Access.Should().Be(new CarAccess(owner, CarShare.RevisionBaseStep, true, true));
		held.Access.ToRowRevision(held.Access.ToSeenRevision(4)).Should().Be(4);
		await spaces.Received(1).EnterAsync(owner.Value, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the owner of a shared car works on its own car, which is marked as shared.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Enter_Owner_ShouldHoldTheOwnCarAsShared()
	{
		using var held = (await Access().EnterAsync(owner.Value, CancellationToken.None)).Value;

		held.Access.Should().Be(new CarAccess(owner, 0, false, true));
	}

	/// <summary>
	/// Verifies that while sharing is switched off everybody has its own car and no share is read.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Enter_SwitchedOff_ShouldHoldTheOwnCarWithoutReadingShares()
	{
		settings.Enabled.Returns(false);

		using var held = (await Access().EnterAsync(member.Value, CancellationToken.None)).Value;

		held.Access.Should().Be(new CarAccess(member, 0, false, false));
		await shares.DidNotReceiveWithAnyArgs().ReadByParticipantAsync(default!, default);
	}
	#endregion

	#region Ended Share Tests
	/// <summary>
	/// Verifies that a share that ends between the first look and the gate refuses the request and releases the gate.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Enter_ShareEndedWhileWaiting_ShouldFailThePreconditionAndReleaseTheGate()
	{
		EndAfterTheFirstRead();

		var entered = await Access().EnterAsync(member.Value, CancellationToken.None);

		entered.Error.Should().Be(AccountResourceErrors.PreconditionFailed);
		entered.ResultExceptionType.Should().Be(ResultExceptionType.Conflict);
		entry.Received(1).Dispose();
	}

	/// <summary>
	/// Verifies that no write handler stores anything when the share ended while it waited.
	/// </summary>
	/// <param name="write">Which write: 0 saves the car, 1 deletes it, 2 sets the timer.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task Write_ShareEndedWhileWaiting_ShouldTouchNoCar(int write)
	{
		EndAfterTheFirstRead();
		var rows = Substitute.For<IAccountResourceRepository<AccountParkingSession>>();
		var unitOfWork = Substitute.For<IUnitOfWork>();
		var sessions = new ResourceStore<AccountParkingSession>(Substitute.For<IUserAccountRepository>(), rows, Substitute.For<IAccountResourceCipher>(), unitOfWork, TimeProvider.System, NullLogger<ResourceStore<AccountParkingSession>>.Instance);
		var seen = CarShare.RevisionBaseStep + 1;
		var document = new ParkingSessionDocument(DateTimeOffset.UtcNow, 50.85, 4.35, null, null, null, null);

		Result result = write switch
		{
			0 => await new SaveParkingSessionCommandHandler(sessions, spaces, Access()).Handle(new SaveParkingSessionCommand(member.Value, document, ResourceWriteCondition.ForRevision(seen)), CancellationToken.None),
			1 => await new DeleteParkingSessionCommandHandler(sessions, spaces, Access()).Handle(new DeleteParkingSessionCommand(member.Value, seen), CancellationToken.None),
			_ => await new ChangeParkingTimerCommandHandler(sessions, Access()).Handle(new ChangeParkingTimerCommand(member.Value, seen, null), CancellationToken.None),
		};

		result.Error.Should().Be(AccountResourceErrors.PreconditionFailed);
		rows.ReceivedCalls().Should().BeEmpty();
		await unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
		await spaces.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, default);
	}
	#endregion

	#region Read Tests
	/// <summary>
	/// Verifies that a member's read during which the share ends answers from the member's own car, never from the former
	/// owner's, and fails no precondition.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Read_ShareEndedWhileWaiting_ShouldAnswerTheOwnState()
	{
		EndAfterTheFirstRead();
		var rows = Substitute.For<IAccountResourceRepository<AccountParkingSession>>();
		var accounts = Substitute.For<IUserAccountRepository>();
		var account = UserAccount.Create(SubjectHash.Create(new string('c', 64)).Value, DateTimeOffset.UtcNow);
		accounts.FindByIdAsync(member, Arg.Any<CancellationToken>()).Returns(account);
		var sessions = new ResourceStore<AccountParkingSession>(accounts, rows, Substitute.For<IAccountResourceCipher>(), Substitute.For<IUnitOfWork>(), TimeProvider.System, NullLogger<ResourceStore<AccountParkingSession>>.Instance);

		var result = await new GetParkingSessionQueryHandler(sessions, Access()).Handle(new GetParkingSessionQuery(member.Value), CancellationToken.None);

		result.Error.Should().Be(AccountResourceErrors.NotFound);
		await rows.DidNotReceive().FindByIdAsync(owner, Arg.Any<CancellationToken>());
		entry.Received(2).Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the access under test.
	/// </summary>
	/// <returns>The access.</returns>
	private CarSessionAccess Access() => new(new CarAccessResolver(shares, settings), spaces);

	/// <summary>
	/// Makes the share of the two, as it is once joined.
	/// </summary>
	/// <returns>The share.</returns>
	private CarShare Joined()
	{
		var now = DateTimeOffset.UtcNow;
		var share = CarShare.Offer(owner, ShareCodeHash.Create(new string('a', 64)).Value, now);
		share.Join(member, CarShare.RevisionBaseStep, now).IsSuccess.Should().BeTrue();
		return share;
	}

	/// <summary>
	/// Lets the first read find the share and every later one find none.
	/// </summary>
	private void EndAfterTheFirstRead()
	{
		shares.ReadByParticipantAsync(Arg.Any<UserAccountId>(), Arg.Any<CancellationToken>()).Returns(Joined(), (CarShare?)null);
	}
	#endregion
}
