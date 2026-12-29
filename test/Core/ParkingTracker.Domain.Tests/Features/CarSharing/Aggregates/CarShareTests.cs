using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Aggregates;
using ParkingTracker.Domain.Features.CarSharing.Errors;
using ParkingTracker.Domain.Features.CarSharing.ValueObjects;

namespace ParkingTracker.Domain.Tests.Features.CarSharing.Aggregates;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CarShare"/>: from a code to a member, the expiry and single use of a code, and what is
///              refused.
/// </summary>
public sealed class CarShareTests
{
	#region Static Instances
	/// <summary>
	/// The moment the code is made.
	/// </summary>
	private static readonly DateTimeOffset Now = new(2026, 12, 28, 23, 0, 0, TimeSpan.FromHours(1));
	#endregion

	#region Fields
	/// <summary>
	/// The owner.
	/// </summary>
	private readonly UserAccountId owner = UserAccountId.New();

	/// <summary>
	/// The second person.
	/// </summary>
	private readonly UserAccountId member = UserAccountId.New();
	#endregion

	#region Offer Tests
	/// <summary>
	/// Verifies that an offered share holds the code for 15 minutes, in UTC, and no member.
	/// </summary>
	[Fact]
	public void Offer_ShouldOpenACodeWithoutAMember()
	{
		var share = CarShare.Offer(owner, Hash('a'), Now);

		share.Id.Should().Be(owner);
		share.CodeHash.Should().Be(Hash('a'));
		share.CodeExpiresAt.Should().Be(Now.AddMinutes(15));
		share.CodeExpiresAt.Value.Offset.Should().Be(TimeSpan.Zero);
		share.MemberId.Should().BeNull();
		share.RevisionBase.Should().BeNull();
		share.JoinedOn.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a new code replaces the old one with its own expiry.
	/// </summary>
	[Fact]
	public void ReplaceCode_WithoutAMember_ShouldReplaceTheCodeAndItsExpiry()
	{
		var share = CarShare.Offer(owner, Hash('a'), Now);

		var replaced = share.ReplaceCode(Hash('b'), Now.AddMinutes(20));

		replaced.IsSuccess.Should().BeTrue();
		share.CodeHash.Should().Be(Hash('b'));
		share.CodeExpiresAt.Should().Be(Now.AddMinutes(35));
	}

	/// <summary>
	/// Verifies that a shared car gets no new code.
	/// </summary>
	[Fact]
	public void ReplaceCode_WithAMember_ShouldBeRefused()
	{
		var share = Joined();

		var replaced = share.ReplaceCode(Hash('b'), Now);

		replaced.Error.Should().Be(CarShareErrors.AlreadyShared);
		share.CodeHash.Should().BeNull();
	}
	#endregion

	#region Join Tests
	/// <summary>
	/// Verifies that joining keeps the member, the revision base and the day in UTC, and uses the code up.
	/// </summary>
	[Fact]
	public void Join_OpenCode_ShouldKeepTheMemberAndUseTheCode()
	{
		var share = Joined();

		share.MemberId.Should().Be(member);
		share.RevisionBase.Should().Be(CarShare.RevisionBaseStep * 3);
		share.JoinedOn.Should().Be(new DateOnly(2026, 12, 28));
		share.CodeHash.Should().BeNull();
		share.CodeExpiresAt.Should().BeNull();
		share.HasOpenCode(Now).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a code works once: a second account is refused.
	/// </summary>
	[Fact]
	public void Join_UsedCode_ShouldBeRefused()
	{
		var share = Joined();

		var second = share.Join(UserAccountId.New(), CarShare.RevisionBaseStep, Now);

		second.Error.Should().Be(CarShareErrors.CodeInvalid);
		share.MemberId.Should().Be(member);
	}

	/// <summary>
	/// Verifies that a code works until just before its expiry and not from then on.
	/// </summary>
	/// <param name="ticksBeforeExpiry">How long before the expiry the code is entered.</param>
	/// <param name="accepted">Whether it is accepted.</param>
	[Theory]
	[InlineData(1, true)]
	[InlineData(0, false)]
	public void Join_AroundTheExpiry_ShouldAcceptOnlyBeforeIt(long ticksBeforeExpiry, bool accepted)
	{
		var share = CarShare.Offer(owner, Hash('a'), Now);

		var joined = share.Join(member, CarShare.RevisionBaseStep, Now + CarShare.CodeLifetime - TimeSpan.FromTicks(ticksBeforeExpiry));

		joined.IsSuccess.Should().Be(accepted);
	}

	/// <summary>
	/// Verifies that the owner cannot join its own car, and that the code stays open.
	/// </summary>
	[Fact]
	public void Join_Owner_ShouldBeRefusedAndKeepTheCode()
	{
		var share = CarShare.Offer(owner, Hash('a'), Now);

		var joined = share.Join(owner, CarShare.RevisionBaseStep, Now);

		joined.Error.Should().Be(CarShareErrors.OwnCode);
		share.HasOpenCode(Now).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that the revision base has to be a positive multiple of 2^31.
	/// </summary>
	/// <param name="revisionBase">The number.</param>
	[Theory]
	[InlineData(0L)]
	[InlineData(-2147483648L)]
	[InlineData(2147483649L)]
	public void Join_OtherRevisionBase_ShouldBeRefused(long revisionBase)
	{
		var share = CarShare.Offer(owner, Hash('a'), Now);

		var joined = share.Join(member, revisionBase, Now);

		joined.Error.Should().Be(CarShareErrors.RevisionBaseInvalid);
		share.MemberId.Should().BeNull();
	}

	/// <summary>
	/// Verifies that a hash of another shape is refused.
	/// </summary>
	[Fact]
	public void CodeHash_OtherShape_ShouldBeRefused()
	{
		ShareCodeHash.Create("ABCD-EFGH").Error.Should().Be(CarShareErrors.CodeHashInvalid);
	}
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Builds the hash of a code.
	/// </summary>
	/// <param name="character">The character the hash repeats.</param>
	/// <returns>The hash.</returns>
	private static ShareCodeHash Hash(char character) => ShareCodeHash.Create(new string(character, 64)).Value;

	/// <summary>
	/// Builds a share that the member joined.
	/// </summary>
	/// <returns>The share.</returns>
	private CarShare Joined()
	{
		var share = CarShare.Offer(owner, Hash('a'), Now);
		share.Join(member, CarShare.RevisionBaseStep * 3, Now).IsSuccess.Should().BeTrue();
		return share;
	}
	#endregion
}
