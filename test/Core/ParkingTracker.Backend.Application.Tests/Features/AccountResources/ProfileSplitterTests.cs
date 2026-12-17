using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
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
/// Purpose     : Unit tests of <see cref="ProfileSplitter"/> (ADR-0043), the move of a profile into its resource rows: the vehicle is copied
///              into <c>account_vehicles</c> and the payload is emptied, the table wins over the old payload, a deleted vehicle does not
///              come back, a key that is not configured loses nothing and a payload that is damaged for good is emptied.
/// </summary>
public sealed class ProfileSplitterTests
{
	#region Static Instances
	/// <summary>
	/// The account of the tests.
	/// </summary>
	private static readonly UserAccountId Account = new(Guid.NewGuid());
	#endregion

	#region Fields
	/// <summary>
	/// The encrypted profiles.
	/// </summary>
	private readonly IAccountProfileRepository profiles = Substitute.For<IAccountProfileRepository>();

	/// <summary>
	/// The card rows.
	/// </summary>
	private readonly IAccountResourceRepository<AccountCard> cardRows = Substitute.For<IAccountResourceRepository<AccountCard>>();

	/// <summary>
	/// The places rows.
	/// </summary>
	private readonly IAccountResourceRepository<AccountPlaces> placesRows = Substitute.For<IAccountResourceRepository<AccountPlaces>>();

	/// <summary>
	/// The vehicle rows.
	/// </summary>
	private readonly IAccountResourceRepository<AccountVehicle> vehicleRows = Substitute.For<IAccountResourceRepository<AccountVehicle>>();

	/// <summary>
	/// The cipher of the profile document, which gives what a test sets.
	/// </summary>
	private readonly FakeProfileCipher profileCipher = new();

	/// <summary>
	/// The cipher of the resources, which records what it encrypts.
	/// </summary>
	private readonly RecordingResourceCipher resourceCipher = new();

	/// <summary>
	/// The unit of work, shared by every store as in the application.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 17, 3, 0, 0, TimeSpan.Zero));
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ProfileSplitterTests"/> class.
	/// </summary>
	public ProfileSplitterTests()
	{
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Success()));
	}
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the vehicle of a moved profile is copied into a row of its own and the payload is emptied.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_MovedProfileWithAVehicle_ShouldCopyTheVehicleAndEmptyThePayload()
	{
		var profile = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.Value.Should().BeTrue();
		var row = Captured(vehicleRows);
		row.Revision.Should().Be(profile.Revision + 1, "an ETag of the profile must never match the new row");
		row.SchemaVersion.Should().Be(EncryptedAccountResource.DocumentSchemaVersion);
		profile.HasPayload.Should().BeFalse();
		profile.PayloadReducedOn.Should().Be(new DateOnly(2026, 12, 17));
		await cardRows.DidNotReceive().AddAsync(Arg.Any<AccountCard>(), Arg.Any<CancellationToken>());
		await placesRows.DidNotReceive().AddAsync(Arg.Any<AccountPlaces>(), Arg.Any<CancellationToken>());
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that the copy encrypts the vehicle document of the profile, and only that document, under the purpose of the vehicle.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_MovedProfileWithAVehicle_ShouldEncryptTheVehicleUnderItsOwnPurpose()
	{
		var profile = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));

		_ = await Splitter().SplitAsync(Account, CancellationToken.None);

		var call = resourceCipher.EncryptCalls.Should().ContainSingle().Subject;
		call.Purpose.Should().Be("vehicle");
		call.Revision.Should().Be(profile.Revision + 1);
		var plain = ResourceJson.TryDeserialize<ProfileVehicleSection>(call.Plain)!;
		plain.Should().BeEquivalentTo(ProfileTestData.Vehicle());
	}

	/// <summary>
	/// Verifies that a vehicle row that exists wins over the old payload, and that a tombstone is a row: a vehicle that was deleted does not come back.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_AccountWithAVehicleRowOrATombstone_ShouldNotCopyTheOldVehicle()
	{
		var profile = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));
		var tombstone = AccountVehicle.Create(Account, EncryptedAccountResource.DocumentSchemaVersion, Encrypted(), new DateOnly(2026, 12, 1)).Value;
		tombstone.Tombstone(new DateOnly(2026, 12, 2));
		_ = vehicleRows.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(Task.FromResult<AccountVehicle?>(tombstone));

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.Value.Should().BeTrue();
		await vehicleRows.DidNotReceive().AddAsync(Arg.Any<AccountVehicle>(), Arg.Any<CancellationToken>());
		await vehicleRows.DidNotReceive().UpdateAsync(Arg.Any<AccountVehicle>(), Arg.Any<CancellationToken>());
		tombstone.HasPayload.Should().BeFalse();
		profile.HasPayload.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a vehicle row that holds an older vehicle than the profile's (an older release wrote it after a rollback) is replaced
	/// by the newer one with a higher revision, so nothing is emptied silently.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_ProfileVehicleNewerThanTheRow_ShouldReplaceTheRowAndRaiseItsRevision()
	{
		var profile = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));
		var row = LiveVehicleRow(ProfileTestData.Vehicle() with { UpdatedAt = ProfileTestData.Vehicle().UpdatedAt.AddDays(-3) });

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.Value.Should().BeTrue();
		row.Revision.Should().Be(2);
		var call = resourceCipher.EncryptCalls.Should().ContainSingle().Subject;
		call.Revision.Should().Be(2);
		ResourceJson.TryDeserialize<ProfileVehicleSection>(call.Plain)!.Should().BeEquivalentTo(ProfileTestData.Vehicle());
		await vehicleRows.Received(1).UpdateAsync(row, Arg.Any<CancellationToken>());
		profile.HasPayload.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a vehicle row that is newer than the profile's vehicle is left alone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_ProfileVehicleOlderThanTheRow_ShouldKeepTheRow()
	{
		_ = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));
		var row = LiveVehicleRow(ProfileTestData.Vehicle() with { UpdatedAt = ProfileTestData.Vehicle().UpdatedAt.AddDays(3) });

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.Value.Should().BeTrue();
		row.Revision.Should().Be(1);
		resourceCipher.EncryptCalls.Should().BeEmpty();
		await vehicleRows.DidNotReceive().UpdateAsync(Arg.Any<AccountVehicle>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a tombstone left before the day the profile's vehicle was written is replaced by that newer vehicle, one revision above.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_ProfileVehicleNewerThanATombstone_ShouldReviveItAboveTheTombstone()
	{
		_ = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));
		var tombstone = AccountVehicle.Create(Account, EncryptedAccountResource.DocumentSchemaVersion, Encrypted(), new DateOnly(2000, 1, 1)).Value;
		tombstone.Tombstone(new DateOnly(2000, 1, 2));
		_ = vehicleRows.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(Task.FromResult<AccountVehicle?>(tombstone));

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.Value.Should().BeTrue();
		tombstone.HasPayload.Should().BeTrue();
		tombstone.Revision.Should().Be(3);
	}

	/// <summary>
	/// Verifies that a payload that decrypts but is not a document this release reads is kept and the move fails, so the failure is recorded.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_PayloadThatDecryptsButIsNotADocument_ShouldFailAndKeepThePayload()
	{
		var profile = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Success(System.Text.Encoding.UTF8.GetBytes("{\"schemaVersion\": \"from-the-future\"}"));

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(ProfileErrors.DocumentUnsupported);
		profile.HasPayload.Should().BeTrue();
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a save that loses the race with another move starts again from a clean context and then finds the profile moved,
	/// so the caller sees a success and never a conflict.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_SaveLosesTheRaceWithAnotherMove_ShouldStartAgainAndSucceed()
	{
		var profile = StoreProfile(moved: true);
		var done = AccountProfile.Create(Account, 1, EncryptedProfile.Create("0123abcd", [1, 2, 3]).Value, new DateOnly(2026, 10, 1)).Value;
		done.MarkMoved(new DateOnly(2026, 11, 1));
		done.ClearPayload(new DateOnly(2026, 12, 17));
		_ = profiles.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(profile, done);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(ParkingTracker.Backend.Application.Features.AccountResources.Errors.AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict)));

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.IsSuccess.Should().BeTrue();
		result.Value.Should().BeFalse();
		profiles.Received(1).DiscardPendingChanges();
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that when the second attempt also loses the race the failure is returned, the changes were discarded exactly once and the
	/// payload is kept, so the next run tries again.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_SaveLosesTheRaceTwice_ShouldReturnTheFailureAndKeepThePayload()
	{
		var first = AccountProfile.Create(Account, 1, EncryptedProfile.Create("0123abcd", [1, 2, 3]).Value, new DateOnly(2026, 10, 1)).Value;
		first.MarkMoved(new DateOnly(2026, 11, 1));
		var second = AccountProfile.Create(Account, 1, EncryptedProfile.Create("0123abcd", [1, 2, 3]).Value, new DateOnly(2026, 10, 1)).Value;
		second.MarkMoved(new DateOnly(2026, 11, 1));
		_ = profiles.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(first, second);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(ParkingTracker.Backend.Application.Features.AccountResources.Errors.AccountResourceErrors.PreconditionFailed, ResultExceptionType.Conflict)));

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(ParkingTracker.Backend.Application.Features.AccountResources.Errors.AccountResourceErrors.PreconditionFailed);
		profiles.Received(1).DiscardPendingChanges();
		await unitOfWork.Received(2).SaveChangesAsync(Arg.Any<CancellationToken>());
		await profiles.Received(2).FindByIdAsync(Account, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a profile without a vehicle ends with an empty payload and no vehicle row.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_ProfileWithoutAVehicle_ShouldEmptyThePayloadAndAddNoRow()
	{
		var profile = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid() with { Vehicle = null }));

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.Value.Should().BeTrue();
		profile.HasPayload.Should().BeFalse();
		await vehicleRows.DidNotReceive().AddAsync(Arg.Any<AccountVehicle>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a profile that was never split gets its card and places rows and its vehicle row in one save, and its payload emptied.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_UnmovedProfile_ShouldSplitAndCopyEverythingInOneSave()
	{
		var profile = StoreProfile(moved: false);
		profileCipher.DecryptResult = Result.Success(ProfileDocumentJson.Serialize(ProfileTestData.Valid()));

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.Value.Should().BeTrue();
		_ = Captured(cardRows);
		_ = Captured(placesRows);
		_ = Captured(vehicleRows);
		profile.IsMoved.Should().BeTrue();
		profile.NeedsMove.Should().BeFalse();
		await unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a key that is not configured fails the move and keeps the payload, so nothing is lost to a key that is missing for a day.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_PayloadWithAnUnknownKey_ShouldFailAndKeepThePayload()
	{
		var profile = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Failure<byte[]>(ProfileErrors.KeyUnknown);

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		profile.HasPayload.Should().BeTrue();
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a payload that is damaged for good, which nobody can read, is emptied so it cannot hold up the drop of the table.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_DamagedPayload_ShouldEmptyThePayloadWithoutRows()
	{
		var profile = StoreProfile(moved: true);
		profileCipher.DecryptResult = Result.Failure<byte[]>(ProfileErrors.Unreadable);

		var result = await Splitter().SplitAsync(Account, CancellationToken.None);

		result.Value.Should().BeTrue();
		profile.HasPayload.Should().BeFalse();
		await vehicleRows.DidNotReceive().AddAsync(Arg.Any<AccountVehicle>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a profile that is moved and holds no payload, and an account without a profile, are left alone.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SplitAsync_NothingLeftToMove_ShouldDoNothing()
	{
		var done = StoreProfile(moved: true);
		done.ClearPayload(new DateOnly(2026, 12, 1));
		var other = UserAccountId.New();

		var first = await Splitter().SplitAsync(Account, CancellationToken.None);
		var second = await Splitter().SplitAsync(other, CancellationToken.None);

		first.Value.Should().BeFalse();
		second.Value.Should().BeFalse();
		await unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the splitter on the fake ports.
	/// </summary>
	/// <returns>The splitter.</returns>
	private ProfileSplitter Splitter()
	{
		return new ProfileSplitter(profiles, profileCipher, Store(cardRows), Store(placesRows), Store(vehicleRows), clock, NullLogger<ProfileSplitter>.Instance);
	}

	/// <summary>
	/// Builds the store of a resource on the fake ports.
	/// </summary>
	/// <typeparam name="TResource">The resource.</typeparam>
	/// <param name="rows">The rows of the resource.</param>
	/// <returns>The store.</returns>
	private ResourceStore<TResource> Store<TResource>(IAccountResourceRepository<TResource> rows)
		where TResource : EncryptedAccountResource, IEncryptedAccountResource<TResource>
	{
		return new ResourceStore<TResource>(Substitute.For<IUserAccountRepository>(), rows, resourceCipher, unitOfWork, clock, NullLogger<ResourceStore<TResource>>.Instance);
	}

	/// <summary>
	/// Makes the repository hold the profile of the account, with a payload.
	/// </summary>
	/// <param name="moved">Whether the profile was split already.</param>
	/// <returns>The stored profile.</returns>
	private AccountProfile StoreProfile(bool moved)
	{
		var profile = AccountProfile.Create(Account, 1, EncryptedProfile.Create("0123abcd", [1, 2, 3]).Value, new DateOnly(2026, 10, 1)).Value;
		if (moved)
		{
			profile.MarkMoved(new DateOnly(2026, 11, 1));
		}

		_ = profiles.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(profile);
		return profile;
	}

	/// <summary>
	/// Makes the vehicle repository hold a row that holds a vehicle, which the cipher of the resources opens.
	/// </summary>
	/// <param name="stored">The vehicle the row holds.</param>
	/// <returns>The stored row.</returns>
	private AccountVehicle LiveVehicleRow(ProfileVehicleSection stored)
	{
		var row = AccountVehicle.Create(Account, EncryptedAccountResource.DocumentSchemaVersion, Encrypted(), new DateOnly(2026, 12, 1)).Value;
		resourceCipher.DecryptResult = Result.Success(ResourceJson.Serialize(stored));
		_ = vehicleRows.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(Task.FromResult<AccountVehicle?>(row));
		return row;
	}

	/// <summary>
	/// Builds a valid encrypted document.
	/// </summary>
	/// <returns>The encrypted document.</returns>
	private static EncryptedProfile Encrypted()
	{
		return EncryptedProfile.Create("00000001", new byte[64]).Value;
	}

	/// <summary>
	/// Gets the one row that was added to a repository.
	/// </summary>
	/// <typeparam name="TResource">The resource.</typeparam>
	/// <param name="rows">The repository.</param>
	/// <returns>The added row.</returns>
	private static TResource Captured<TResource>(IAccountResourceRepository<TResource> rows)
		where TResource : EncryptedAccountResource
	{
		return rows.ReceivedCalls()
			.Where(call => string.Equals(call.GetMethodInfo().Name, nameof(rows.AddAsync), StringComparison.Ordinal))
			.Select(call => (TResource)call.GetArguments()[0]!)
			.Should().ContainSingle().Subject;
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A cipher of the resources that records what it is asked to encrypt and gives a fixed payload, because a substitute cannot
	///              take a span.
	/// </summary>
	private sealed class RecordingResourceCipher : IAccountResourceCipher
	{
		#region Properties
		/// <summary>
		/// Gets what was encrypted.
		/// </summary>
		public List<(string Purpose, long Revision, byte[] Plain)> EncryptCalls { get; } = [];

		/// <summary>
		/// Gets or sets what a decryption gives; unreadable until a test sets it.
		/// </summary>
		public Result<byte[]> DecryptResult { get; set; } = Result.Failure<byte[]>(ProfileErrors.Unreadable);
		#endregion

		#region IAccountResourceCipher Implementation
		/// <inheritdoc />
		public EncryptedProfile Encrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, ReadOnlySpan<byte> plaintext)
		{
			EncryptCalls.Add((purpose, revision, plaintext.ToArray()));
			return Encrypted();
		}

		/// <inheritdoc />
		public Result<byte[]> Decrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, EncryptedProfile encrypted)
		{
			return DecryptResult;
		}
		#endregion
	}
	#endregion
}
