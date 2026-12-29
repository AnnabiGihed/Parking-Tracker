using System.Linq.Expressions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Backend.Application.Features.CarSharing.Commands.CreateCarShareCode;
using ParkingTracker.Backend.Application.Features.CarSharing.Commands.JoinCarShare;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the join under concurrency (ADR-0058): no database rule stops two accounts from joining each other,
///              so the gate of the shares has to be held over the check and the save. The repository answers slowly, so that two
///              joins that are not kept apart both pass their checks.
/// </summary>
public sealed class JoinCarShareCommandHandlerTests : IDisposable
{
	#region Fields
	/// <summary>
	/// The shares.
	/// </summary>
	private readonly SlowShares shares = new();

	/// <summary>
	/// The gate of the shares.
	/// </summary>
	private readonly CarShareGate gate = new();

	/// <summary>
	/// The gate of the cars.
	/// </summary>
	private readonly OccupiedSpaceGate cars = new();

	/// <summary>
	/// The claims, which enter the real gate of the cars.
	/// </summary>
	private readonly IOccupiedSpaceClaims spaces = Substitute.For<IOccupiedSpaceClaims>();

	/// <summary>
	/// The parked cars.
	/// </summary>
	private readonly IAccountResourceRepository<AccountParkingSession> rows = Substitute.For<IAccountResourceRepository<AccountParkingSession>>();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="JoinCarShareCommandHandlerTests"/> class.
	/// </summary>
	public JoinCarShareCommandHandlerTests()
	{
		spaces.EnterAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => cars.EnterAsync(call.ArgAt<Guid>(0), call.ArgAt<CancellationToken>(1)));
		spaces.EnterAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(call => cars.EnterAsync(call.ArgAt<Guid>(0), call.ArgAt<Guid>(1), call.ArgAt<CancellationToken>(2)));
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		gate.Dispose();
		cars.Dispose();
	}
	#endregion

	#region Concurrency Tests
	/// <summary>
	/// Verifies that of two accounts that enter each other's code at the same moment only one joins, so that no chain forms.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_TwoCrossJoins_ShouldLetOnlyOneThrough()
	{
		var first = UserAccountId.New();
		var second = UserAccountId.New();
		var firstCode = await CodeOfAsync(first);
		var secondCode = await CodeOfAsync(second);

		var results = await Task.WhenAll(JoinAsync(first, secondCode), JoinAsync(second, firstCode));

		results.Count(result => result.IsSuccess).Should().Be(1);
		shares.All.Should().ContainSingle().Which.MemberId.Should().NotBeNull();
	}

	/// <summary>
	/// Verifies that a code entered twice at the same moment lets one account in.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_TwoJoinsWithOneCode_ShouldLetOnlyOneThrough()
	{
		var code = await CodeOfAsync(UserAccountId.New());

		var results = await Task.WhenAll(JoinAsync(UserAccountId.New(), code), JoinAsync(UserAccountId.New(), code));

		results.Count(result => result.IsSuccess).Should().Be(1);
	}
	#endregion

	#region Save In Flight Tests
	/// <summary>
	/// Verifies that a join waits for a save of the joiner's own car that is under way, and then sees the car.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_WhileTheJoinersCarIsBeingSaved_ShouldAnswerCarStillSaved()
	{
		var member = UserAccountId.New();
		var code = await CodeOfAsync(UserAccountId.New());
		var saving = (await Cars().EnterAsync(member.Value, CancellationToken.None)).Value;

		var joining = JoinAsync(member, code);
		await Task.Delay(200);
		joining.IsCompleted.Should().BeFalse();
		var encrypted = EncryptedProfile.Create("00000001", new byte[64]).Value;
		var row = AccountParkingSession.Create(member, EncryptedAccountResource.DocumentSchemaVersion, encrypted, DateOnly.FromDateTime(DateTime.UtcNow)).Value;
		rows.FindByIdAsync(member, Arg.Any<CancellationToken>()).Returns(row);
		saving.Dispose();

		(await joining).Error.Should().Be(CarShareErrors.CarStillSaved);
	}

	/// <summary>
	/// Verifies that a save of the joiner that arrives while the join is being saved waits for it and is then refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ASaveArrivingDuringTheJoin_ShouldFailThePreconditionOfTheSave()
	{
		var member = UserAccountId.New();
		var code = await CodeOfAsync(UserAccountId.New());
		var committed = new TaskCompletionSource<Result>();
		var unitOfWork = Substitute.For<IUnitOfWork>();
		unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(committed.Task);
		var share = shares.All.Single();
		shares.HideMemberUntil(committed.Task);

		var joining = Join(unitOfWork).Handle(new JoinCarShareCommand(member.Value, code), CancellationToken.None);
		while (share.MemberId is null)
		{
			await Task.Delay(10);
		}

		var saving = Cars().EnterAsync(member.Value, CancellationToken.None);
		await Task.Delay(200);
		saving.IsCompleted.Should().BeFalse();
		committed.SetResult(Result.Success());

		(await joining).IsSuccess.Should().BeTrue();
		(await saving).Error.Should().Be(AccountResourceErrors.PreconditionFailed);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a code for an account.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <returns>The code.</returns>
	private async Task<string> CodeOfAsync(UserAccountId accountId)
	{
		var handler = new CreateCarShareCodeCommandHandler(shares, Settings(), gate, Saving(), TimeProvider.System);
		return (await handler.Handle(new CreateCarShareCodeCommand(accountId.Value), CancellationToken.None).ConfigureAwait(false)).Value.Code;
	}

	/// <summary>
	/// Joins with a code.
	/// </summary>
	/// <param name="accountId">The joining account.</param>
	/// <param name="code">The code.</param>
	/// <returns>The result.</returns>
	private async Task<Result> JoinAsync(UserAccountId accountId, string code)
	{
		var handler = Join(Saving());
		return await handler.Handle(new JoinCarShareCommand(accountId.Value, code), CancellationToken.None).ConfigureAwait(false);
	}

	/// <summary>
	/// Builds the join handler over the real gate of the cars.
	/// </summary>
	/// <param name="unitOfWork">Saves the join.</param>
	/// <returns>The handler.</returns>
	private JoinCarShareCommandHandler Join(IUnitOfWork unitOfWork)
	{
		var sessions = new ResourceStore<AccountParkingSession>(Substitute.For<IUserAccountRepository>(), rows, Substitute.For<IAccountResourceCipher>(), Saving(), TimeProvider.System, NullLogger<ResourceStore<AccountParkingSession>>.Instance);
		return new JoinCarShareCommandHandler(shares, Settings(), gate, sessions, spaces, unitOfWork, TimeProvider.System);
	}

	/// <summary>
	/// Builds the access that the writes of a car use.
	/// </summary>
	/// <returns>The access.</returns>
	private CarSessionAccess Cars() => new(new CarAccessResolver(shares, Settings()), spaces);

	/// <summary>
	/// Builds the setting, on.
	/// </summary>
	/// <returns>The setting.</returns>
	private static ICarSharingSettings Settings()
	{
		var settings = Substitute.For<ICarSharingSettings>();
		settings.Enabled.Returns(true);
		return settings;
	}

	/// <summary>
	/// Builds a unit of work that saves.
	/// </summary>
	/// <returns>The unit of work.</returns>
	private static IUnitOfWork Saving()
	{
		var unitOfWork = Substitute.For<IUnitOfWork>();
		unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Result.Success());
		return unitOfWork;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : The shares in memory; every lookup takes a while.
	/// </summary>
	private sealed class SlowShares : ICarShareRepository
	{
		#region Fields
		/// <summary>
		/// Completes when the last change is committed.
		/// </summary>
		private Task committed = Task.CompletedTask;
		#endregion

		#region Properties
		/// <summary>
		/// Gets the stored shares.
		/// </summary>
		public List<CarShare> All { get; } = [];
		#endregion

		#region Public Methods
		/// <summary>
		/// Keeps readers from seeing a member until a save is committed, as the database does.
		/// </summary>
		/// <param name="commit">Completes when the change is committed.</param>
		public void HideMemberUntil(Task commit)
		{
			committed = commit;
		}

		/// <inheritdoc />
		public Task<CarShare?> FindByIdAsync(UserAccountId id, CancellationToken ct = default) => FindAsync(share => share.Id == id);

		/// <inheritdoc />
		public Task<CarShare?> FindByMemberAsync(UserAccountId memberId, CancellationToken cancellationToken = default) => FindAsync(share => share.MemberId == memberId);

		/// <inheritdoc />
		public Task<CarShare?> FindByCodeHashAsync(ShareCodeHash codeHash, CancellationToken cancellationToken = default) => FindAsync(share => share.CodeHash == codeHash);

		/// <inheritdoc />
		public Task<CarShare?> ReadByParticipantAsync(UserAccountId accountId, CancellationToken cancellationToken = default) => FindAsync(share => committed.IsCompleted && (share.MemberId == accountId || share.Id == accountId));

		/// <inheritdoc />
		public Task AddAsync(CarShare entity, CancellationToken cancellationToken = default)
		{
			All.Add(entity);
			return Task.CompletedTask;
		}

		/// <inheritdoc />
		public Task UpdateAsync(CarShare entity, CancellationToken cancellationToken = default) => Task.CompletedTask;

		/// <inheritdoc />
		public Task DeleteAsync(CarShare entity, CancellationToken cancellationToken = default)
		{
			_ = All.Remove(entity);
			return Task.CompletedTask;
		}

		/// <inheritdoc />
		public Task<bool> ExistsAsync(Expression<Func<CarShare, bool>> predicate, CancellationToken ct = default) => Task.FromResult(All.Exists(share => predicate.Compile()(share)));
		#endregion

		#region Private Helpers
		/// <summary>
		/// Finds a share after a pause.
		/// </summary>
		/// <param name="matches">Which share.</param>
		/// <returns>The share, or <see langword="null"/>.</returns>
		private async Task<CarShare?> FindAsync(Predicate<CarShare> matches)
		{
			await Task.Delay(20).ConfigureAwait(false);
			return All.Find(matches);
		}
		#endregion
	}
	#endregion
}
