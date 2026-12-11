using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Commands.ReduceProfile;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.Accounts.Services;
using ParkingTracker.Backend.Application.Tests.Features.Accounts;
using ParkingTracker.Contracts.Features.Profiles;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="ReduceProfileCommandHandler"/> (ADR-0043): the vehicle survives the reduction of the kept payload,
///              a profile without a vehicle ends with an empty payload, a payload that cannot be read is left as it is, and a profile that
///              was split recently or is not split is not touched.
/// </summary>
public sealed class ReduceProfileCommandHandlerTests
{
	#region Fields
	/// <summary>
	/// The clock, fixed at 2026-12-11, which is 40 days after the split on 2026-11-01 that most tests use.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 11, 3, 0, 0, TimeSpan.Zero));

	/// <summary>
	/// The encrypted profiles.
	/// </summary>
	private readonly IAccountProfileRepository profiles = Substitute.For<IAccountProfileRepository>();

	/// <summary>
	/// The cipher, which records what it is asked.
	/// </summary>
	private readonly FakeProfileCipher cipher = new();

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReduceProfileCommandHandlerTests"/> class.
	/// </summary>
	public ReduceProfileCommandHandlerTests()
	{
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the vehicle is kept and the home, work place, favourites and card are dropped, under the same revision.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ProfileWithAVehicle_ShouldKeepOnlyTheVehicleUnderTheSameRevision()
	{
		var profile = SplitProfile(new DateOnly(2026, 11, 1));
		cipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));

		var result = await Handler().Handle(new ReduceProfileCommand(profile.Id.Value), CancellationToken.None);

		result.Value.Should().BeTrue();
		var call = cipher.EncryptCalls.Should().ContainSingle().Subject;
		call.Revision.Should().Be(profile.Revision);
		var kept = ProfileDocumentJson.TryDeserialize(call.Plain)!;
		kept.Vehicle.Should().BeEquivalentTo(ProfileTestData.Valid().Vehicle);
		kept.Home.Should().BeNull();
		kept.Work.Should().BeNull();
		kept.Card.Should().BeNull();
		kept.Favourites.Places.Should().BeEmpty();
		profile.HasPayload.Should().BeTrue();
		profile.PayloadReducedOn.Should().Be(new DateOnly(2026, 12, 11));
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a profile without a vehicle ends with an empty payload.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ProfileWithoutAVehicle_ShouldEmptyThePayload()
	{
		var profile = SplitProfile(new DateOnly(2026, 11, 1));
		cipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid() with { Vehicle = null }));

		var result = await Handler().Handle(new ReduceProfileCommand(profile.Id.Value), CancellationToken.None);

		result.Value.Should().BeTrue();
		profile.HasPayload.Should().BeFalse();
		cipher.EncryptCalls.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a payload whose key is not configured is left as it is and tried again, so nothing is lost to a missing key.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_PayloadWithAnUnknownKey_ShouldFailAndKeepThePayload()
	{
		var profile = SplitProfile(new DateOnly(2026, 11, 1));
		cipher.DecryptResult = Result.Failure<byte[]>(ProfileErrors.KeyUnknown);

		var result = await Handler().Handle(new ReduceProfileCommand(profile.Id.Value), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		profile.HasPayload.Should().BeTrue();
		profile.PayloadReducedOn.Should().BeNull();
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a payload that is damaged for good is left as it is and marked as reduced, so the pass stops trying it.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_DamagedPayload_ShouldKeepThePayloadAndMarkItReduced()
	{
		var profile = SplitProfile(new DateOnly(2026, 11, 1));
		cipher.DecryptResult = Result.Failure<byte[]>(ProfileErrors.Unreadable);

		var result = await Handler().Handle(new ReduceProfileCommand(profile.Id.Value), CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		profile.HasPayload.Should().BeTrue();
		profile.PayloadReducedOn.Should().NotBeNull();
		cipher.EncryptCalls.Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that the moment the vehicle was cleared survives the reduction, and is all that is kept when there is no vehicle.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_ProfileWithAClearedVehicle_ShouldKeepOnlyTheClearMarker()
	{
		var profile = SplitProfile(new DateOnly(2026, 11, 1));
		var clearedAt = new DateTimeOffset(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);
		var document = ProfileTestData.Valid() with { Vehicle = null, Cleared = new ProfileClearedSections(clearedAt, null, clearedAt, null) };
		cipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(document));

		var result = await Handler().Handle(new ReduceProfileCommand(profile.Id.Value), CancellationToken.None);

		result.Value.Should().BeTrue();
		var kept = ProfileDocumentJson.TryDeserialize(cipher.EncryptCalls.Single().Plain)!;
		kept.Vehicle.Should().BeNull();
		kept.Cleared.Should().Be(new ProfileClearedSections(null, null, clearedAt, null));
	}

	/// <summary>
	/// Verifies that a profile split less than 30 days ago, and one that was already reduced, are not touched.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Handle_RecentlySplitOrAlreadyReduced_ShouldDoNothing()
	{
		var recent = SplitProfile(new DateOnly(2026, 12, 1));
		var reduced = SplitProfile(new DateOnly(2026, 11, 1));
		reduced.ReducePayload(null, new DateOnly(2026, 12, 5));

		var first = await Handler().Handle(new ReduceProfileCommand(recent.Id.Value), CancellationToken.None);
		var second = await Handler().Handle(new ReduceProfileCommand(reduced.Id.Value), CancellationToken.None);

		first.Value.Should().BeFalse();
		second.Value.Should().BeFalse();
		recent.HasPayload.Should().BeTrue();
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the handler on the fake ports.
	/// </summary>
	/// <returns>The handler.</returns>
	private ReduceProfileCommandHandler Handler()
	{
		return new ReduceProfileCommandHandler(profiles, cipher, unitOfWork, clock);
	}

	/// <summary>
	/// Makes the repository hold a profile that was split on a day.
	/// </summary>
	/// <param name="movedOn">The day of the split.</param>
	/// <returns>The stored profile.</returns>
	private AccountProfile SplitProfile(DateOnly movedOn)
	{
		var profile = AccountProfile.Create(UserAccountId.New(), 1, EncryptedProfile.Create("0123abcd", [1, 2, 3]).Value, new DateOnly(2026, 10, 1)).Value;
		profile.MarkMoved(movedOn);
		_ = profiles.FindByIdAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(profile);
		return profile;
	}
	#endregion
}
