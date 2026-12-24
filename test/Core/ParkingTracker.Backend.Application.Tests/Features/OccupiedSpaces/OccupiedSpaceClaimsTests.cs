using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Models;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="OccupiedSpaceClaims"/> (ADR-0054): a space is taken only for a confirmed space of a driver who
///              consents while the feature is on, the same space keeps its claim, another one replaces it, and a release frees it.
/// </summary>
public sealed class OccupiedSpaceClaimsTests : IDisposable
{
	#region Static Instances
	/// <summary>
	/// The account of the tests.
	/// </summary>
	private static readonly UserAccountId Account = UserAccountId.New();

	/// <summary>
	/// The published space the car stands in.
	/// </summary>
	private static readonly MercatorPoint Space = new(484000, 6590000);
	#endregion

	#region Fields
	/// <summary>
	/// The switch.
	/// </summary>
	private readonly IOccupiedSpaceSettings settings = Substitute.For<IOccupiedSpaceSettings>();

	/// <summary>
	/// The occupied spaces.
	/// </summary>
	private readonly IOccupiedSpaceStore spaces = Substitute.For<IOccupiedSpaceStore>();

	/// <summary>
	/// The rows of the parked cars.
	/// </summary>
	private readonly IAccountResourceRepository<AccountParkingSession> rows = Substitute.For<IAccountResourceRepository<AccountParkingSession>>();

	/// <summary>
	/// The preferences.
	/// </summary>
	private readonly IAccountPreferencesRepository preferences = Substitute.For<IAccountPreferencesRepository>();

	/// <summary>
	/// The gate, which no test enters.
	/// </summary>
	private readonly OccupiedSpaceGate gate = new();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 23, 10, 15, 0, TimeSpan.Zero));

	/// <summary>
	/// The parked cars.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> sessions;

	/// <summary>
	/// The claims under test.
	/// </summary>
	private readonly OccupiedSpaceClaims claims;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceClaimsTests"/> class with the feature on, a consenting account and a
	/// published space at any position.
	/// </summary>
	public OccupiedSpaceClaimsTests()
	{
		_ = settings.Enabled.Returns(true);
		_ = spaces.FindPublishedSpaceAsync(Arg.Any<GeoPoint>(), Arg.Any<CancellationToken>()).Returns(Space);
		var chosen = AccountPreferences.CreateEmpty(Account, new DateOnly(2026, 12, 23));
		chosen.GiveOccupiedSpaceConsent(OccupiedSpaceRules.NoticeVersion, new DateOnly(2026, 12, 23));
		_ = preferences.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(chosen);
		sessions = new ResourceStore<AccountParkingSession>(Substitute.For<IUserAccountRepository>(), rows, new PlainCipher(), Substitute.For<IUnitOfWork>(), clock, NullLogger<ResourceStore<AccountParkingSession>>.Instance);
		claims = new OccupiedSpaceClaims(settings, spaces, sessions, preferences, gate, new OccupiedSpaceChangeLimit(), clock);
	}
	#endregion

	#region Hold Tests
	/// <summary>
	/// Verifies that a confirmed space of a consenting driver is taken at the position of the published space, until 72 hours later.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_ConfirmedSpaceWithConsent_ShouldTakeThePublishedSpace()
	{
		var id = await claims.HoldAsync(Account, Session(), null, CancellationToken.None);

		id.Should().NotBeNull();
		await spaces.Received(1).StageAsync(new OccupiedSpaceClaim(id.Value, Space, OccupiedSpaceRules.ExpiryFrom(clock.GetUtcNow())), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that nothing is taken for a space the driver did not confirm.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_SpaceNotConfirmed_ShouldTakeNothing()
	{
		(await claims.HoldAsync(Account, Session() with { SpaceConfirmed = false }, null, CancellationToken.None)).Should().BeNull();

		await AssertNothingTakenAsync();
	}

	/// <summary>
	/// Verifies that nothing is taken while the feature is off, although the driver consents.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_SwitchedOff_ShouldTakeNothing()
	{
		_ = settings.Enabled.Returns(false);

		(await claims.HoldAsync(Account, Session(), null, CancellationToken.None)).Should().BeNull();

		await AssertNothingTakenAsync();
	}

	/// <summary>
	/// Verifies that nothing is taken for an account without preferences or without this consent, also when it shares anonymously.
	/// </summary>
	/// <param name="hasPreferences">Whether the account has preferences, with the anonymous sharing on.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task HoldAsync_WithoutThisConsent_ShouldTakeNothing(bool hasPreferences)
	{
		var anonymous = AccountPreferences.CreateEmpty(Account, new DateOnly(2026, 12, 23));
		anonymous.GiveAvailabilityConsent("v1", new DateOnly(2026, 12, 23));
		_ = preferences.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(hasPreferences ? anonymous : null);

		(await claims.HoldAsync(Account, Session(), null, CancellationToken.None)).Should().BeNull();

		await AssertNothingTakenAsync();
	}

	/// <summary>
	/// Verifies that nothing is taken where no parking space is published, so nobody can colour a made-up position.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_NoPublishedSpace_ShouldTakeNothing()
	{
		_ = spaces.FindPublishedSpaceAsync(Arg.Any<GeoPoint>(), Arg.Any<CancellationToken>()).Returns((MercatorPoint?)null);

		(await claims.HoldAsync(Account, Session(), null, CancellationToken.None)).Should().BeNull();

		await AssertNothingTakenAsync();
	}

	/// <summary>
	/// Verifies that saving the car again in the same space keeps the claim and moves its end.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_SameSpaceAgain_ShouldKeepTheClaimAndRenewIt()
	{
		var held = Held(Space);
		clock.Advance(TimeSpan.FromHours(5));

		var id = await claims.HoldAsync(Account, Session(), Stored(held.Id), CancellationToken.None);

		id.Should().Be(held.Id);
		await spaces.Received(1).StageAsync(held with { ExpiresAt = OccupiedSpaceRules.ExpiryFrom(clock.GetUtcNow()) }, Arg.Any<CancellationToken>());
		await spaces.DidNotReceiveWithAnyArgs().StageRemovalAsync(Guid.Empty, default);
	}

	/// <summary>
	/// Verifies that another space frees the first one and gets an identifier of its own, so the two cannot be linked.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_AnotherSpace_ShouldFreeTheFirstAndTakeANewClaim()
	{
		var held = Held(new MercatorPoint(1, 1));

		var id = await claims.HoldAsync(Account, Session(), Stored(held.Id), CancellationToken.None);

		id.Should().NotBeNull().And.NotBe(held.Id);
		await spaces.Received(1).StageRemovalAsync(held.Id, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a car that moves to an unconfirmed position frees the space.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_NoLongerConfirmed_ShouldFreeTheSpace()
	{
		var held = Held(Space);

		(await claims.HoldAsync(Account, Session() with { SpaceConfirmed = false }, Stored(held.Id), CancellationToken.None)).Should().BeNull();

		await spaces.Received(1).StageRemovalAsync(held.Id, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that an account that changes space too often takes no more, while the car is still saved.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_TooManyChanges_ShouldTakeNoMore()
	{
		for (var change = 0; change < OccupiedSpaceRules.MaximumChangesPerHour; change++)
		{
			(await claims.HoldAsync(Account, Session(), null, CancellationToken.None)).Should().NotBeNull();
		}

		(await claims.HoldAsync(Account, Session(), null, CancellationToken.None)).Should().BeNull();
	}
	#endregion

	#region Release Tests
	/// <summary>
	/// Verifies that a release frees the space of the stored car, also while the feature is off.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task ReleaseAsync_WithAClaim_ShouldFreeIt()
	{
		var claimId = Guid.NewGuid();
		_ = settings.Enabled.Returns(false);
		_ = rows.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(Stored(claimId));

		await claims.ReleaseAsync(Account, CancellationToken.None);

		await spaces.Received(1).StageRemovalAsync(claimId, Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a release without a parked car, or with a car that takes no space, frees nothing.
	/// </summary>
	/// <param name="hasCar">Whether a car is stored.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task ReleaseAsync_WithoutAClaim_ShouldFreeNothing(bool hasCar)
	{
		_ = rows.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(hasCar ? Stored(null) : null);

		await claims.ReleaseAsync(Account, CancellationToken.None);

		await spaces.DidNotReceiveWithAnyArgs().StageRemovalAsync(Guid.Empty, default);
	}
	#endregion

	#region Car Park Tests
	/// <summary>
	/// Verifies that a car in a car park takes no space, whatever else the phone sends.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task HoldAsync_CarInACarPark_ShouldTakeNothing()
	{
		(await claims.HoldAsync(Account, Session() with { PlaceKind = "CarParkGuessed" }, null, CancellationToken.None)).Should().BeNull();

		await AssertNothingTakenAsync();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		gate.Dispose();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds a parked car in a confirmed space.
	/// </summary>
	/// <returns>The parked car.</returns>
	private static ParkingSessionDocument Session()
	{
		return new ParkingSessionDocument(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero), 50.85, 4.35, null, null, null, null, SpaceConfirmed: true);
	}

	/// <summary>
	/// Builds the stored row of the parked car.
	/// </summary>
	/// <param name="claimId">The claim it holds, or <see langword="null"/>.</param>
	/// <returns>The row.</returns>
	private static AccountParkingSession Stored(Guid? claimId)
	{
		var plain = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(StoredParkingSession.Create(Session(), claimId), System.Text.Json.JsonSerializerOptions.Web);
		return AccountParkingSession.Create(Account, EncryptedAccountResource.DocumentSchemaVersion, new PlainCipher().Encrypt(string.Empty, Account, 1, 1, plain), new DateOnly(2026, 12, 23)).Value;
	}

	/// <summary>
	/// Stores a claim at a position.
	/// </summary>
	/// <param name="position">The position.</param>
	/// <returns>The claim.</returns>
	private OccupiedSpaceClaim Held(MercatorPoint position)
	{
		var held = new OccupiedSpaceClaim(Guid.NewGuid(), position, OccupiedSpaceRules.ExpiryFrom(clock.GetUtcNow()));
		_ = spaces.FindAsync(held.Id, Arg.Any<CancellationToken>()).Returns(held);
		return held;
	}

	/// <summary>
	/// Asserts that no claim was stored.
	/// </summary>
	/// <returns>A task that completes when the assertion has run.</returns>
	private Task AssertNothingTakenAsync()
	{
		return spaces.DidNotReceiveWithAnyArgs().StageAsync(default!, default);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A cipher that keeps the text as it is after a fixed prefix, because a substitute cannot take a span and these tests need to
	///              read back the claim of a stored car.
	/// </summary>
	private sealed class PlainCipher : IAccountResourceCipher
	{
		#region Constants
		/// <summary>
		/// The length of the prefix, which makes the payload as long as an encrypted one must be.
		/// </summary>
		private const int PrefixLength = 40;
		#endregion

		#region IAccountResourceCipher Implementation
		/// <inheritdoc />
		public EncryptedProfile Encrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, ReadOnlySpan<byte> plaintext)
		{
			return EncryptedProfile.Create("0a1b2c3d", [.. new byte[PrefixLength], .. plaintext]).Value;
		}

		/// <inheritdoc />
		public Result<byte[]> Decrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, EncryptedProfile encrypted)
		{
			ArgumentNullException.ThrowIfNull(encrypted);
			return encrypted.Payload.Length < PrefixLength ? Result.Failure<byte[]>(AccountResourceErrors.Unreadable) : encrypted.Payload[PrefixLength..];
		}
		#endregion
	}
	#endregion
}
