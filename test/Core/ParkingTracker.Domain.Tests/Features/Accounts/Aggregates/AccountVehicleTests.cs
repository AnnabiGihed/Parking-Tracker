using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.Errors;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.Accounts.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="AccountVehicle"/> (ADR-0043): its own cipher purpose, a first revision of 1, a replacement that
///              raises the revision, a refused schema version, and a tombstone that empties the payload and keeps the revisions rising.
/// </summary>
public sealed class AccountVehicleTests
{
	#region Static Instances
	/// <summary>
	/// The day of the first write in the tests.
	/// </summary>
	private static readonly DateOnly Today = new(2026, 12, 17);
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that the vehicle is encrypted under a purpose of its own, so a payload of another resource does not decrypt as a vehicle.
	/// </summary>
	[Fact]
	public void GetPurpose_ShouldBeVehicleAndDifferFromTheOtherResources()
	{
		AccountVehicle.GetPurpose().Should().Be("vehicle");
		AccountVehicle.GetPurpose().Should().NotBe(AccountCard.GetPurpose()).And.NotBe(AccountPlaces.GetPurpose()).And.NotBe(AccountParkingSession.GetPurpose());
	}

	/// <summary>
	/// Verifies that a new vehicle takes the account, the document and the day, at revision 1.
	/// </summary>
	[Fact]
	public void Create_NewVehicle_ShouldStartAtRevisionOne()
	{
		var accountId = UserAccountId.New();

		var vehicle = AccountVehicle.Create(accountId, EncryptedAccountResource.DocumentSchemaVersion, Encrypted(1), Today).Value;

		vehicle.Id.Should().Be(accountId);
		vehicle.Revision.Should().Be(EncryptedAccountResource.FirstRevision);
		vehicle.HasPayload.Should().BeTrue();
		vehicle.UpdatedOn.Should().Be(Today);
	}

	/// <summary>
	/// Verifies that a schema version below 1 is refused.
	/// </summary>
	[Fact]
	public void Create_BadSchemaVersion_ShouldFail()
	{
		var result = AccountVehicle.Create(UserAccountId.New(), 0, Encrypted(1), Today);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(AccountErrors.ProfileSchemaVersionInvalid);
	}

	/// <summary>
	/// Verifies that a deletion keeps the row as a tombstone with a higher revision and no payload, and that a replacement revives it above that revision.
	/// </summary>
	[Fact]
	public void Tombstone_ThenReplace_ShouldKeepTheRevisionsRising()
	{
		var vehicle = AccountVehicle.Create(UserAccountId.New(), EncryptedAccountResource.DocumentSchemaVersion, Encrypted(1), Today).Value;

		vehicle.Tombstone(Today.AddDays(1));

		vehicle.HasPayload.Should().BeFalse();
		vehicle.Revision.Should().Be(2);
		_ = vehicle.Replace(EncryptedAccountResource.DocumentSchemaVersion, Encrypted(2), Today.AddDays(2));
		vehicle.Revision.Should().Be(3);
		vehicle.HasPayload.Should().BeTrue();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds an encrypted document of one byte.
	/// </summary>
	/// <param name="value">The byte.</param>
	/// <returns>The encrypted document.</returns>
	private static EncryptedProfile Encrypted(byte value) => EncryptedProfile.Create("0a1b2c3d", [value]).Value;
	#endregion
}
