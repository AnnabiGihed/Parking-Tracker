using ParkingTracker.Domain.Features.Sectors.ValueObjects.StreetSides;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

namespace ParkingTracker.Domain.Tests.Features.SpotDecisions.ValueObjects.Reasons;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the value equality of <see cref="DecisionReason"/> and of the list arguments of <see cref="ReasonArgument"/>,
///              which compare their lists element by element and in order.
/// </summary>
public sealed class ReasonEqualityTests
{
	#region Decision Reason Tests
	/// <summary>
	/// Verifies that reasons with the same code and arguments are equal and share a hash code.
	/// </summary>
	[Fact]
	public void Equals_SameCodeAndArguments_ShouldBeEqualWithSameHash()
	{
		var first = DecisionReason.Of(ReasonCode.Offline, ReasonArgument.Raw("a"), ReasonArgument.Metres(5));
		var second = DecisionReason.Of(ReasonCode.Offline, ReasonArgument.Raw("a"), ReasonArgument.Metres(5));

		first.Equals(second).Should().BeTrue();
		first.GetHashCode().Should().Be(second.GetHashCode());
	}

	/// <summary>
	/// Verifies that the order of the arguments matters.
	/// </summary>
	[Fact]
	public void Equals_ArgumentsInOtherOrder_ShouldNotBeEqual()
	{
		var first = DecisionReason.Of(ReasonCode.Offline, ReasonArgument.Raw("a"), ReasonArgument.Raw("b"));
		var second = DecisionReason.Of(ReasonCode.Offline, ReasonArgument.Raw("b"), ReasonArgument.Raw("a"));

		first.Equals(second).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that reasons with different codes are not equal.
	/// </summary>
	[Fact]
	public void Equals_DifferentCode_ShouldNotBeEqual()
	{
		var first = DecisionReason.Of(ReasonCode.Offline, ReasonArgument.Raw("a"));
		var second = DecisionReason.Of(ReasonCode.OffStreet, ReasonArgument.Raw("a"));

		first.Equals(second).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a reason is not equal to <see langword="null"/> or to another type.
	/// </summary>
	[Fact]
	public void Equals_NullOrOtherType_ShouldNotBeEqual()
	{
		var reason = DecisionReason.Of(ReasonCode.Offline);

		reason.Equals((object)"Offline").Should().BeFalse();
		reason.Equals((DecisionReason?)null).Should().BeFalse();
	}
	#endregion

	#region House Numbers Argument Tests
	/// <summary>
	/// Verifies that the same house numbers in the same order are equal and share a hash code.
	/// </summary>
	[Fact]
	public void Equals_HouseNumbersSameOrder_ShouldBeEqualWithSameHash()
	{
		var first = ReasonArgument.HouseNumbers(["1", "3"]);
		var second = ReasonArgument.HouseNumbers(["1", "3"]);

		first.Equals(second).Should().BeTrue();
		first.GetHashCode().Should().Be(second.GetHashCode());
	}

	/// <summary>
	/// Verifies that house numbers in another order are not equal.
	/// </summary>
	[Fact]
	public void Equals_HouseNumbersOtherOrder_ShouldNotBeEqual()
	{
		ReasonArgument.HouseNumbers(["1", "3"]).Equals(ReasonArgument.HouseNumbers(["3", "1"])).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that different house numbers, <see langword="null"/> and another argument type are not equal.
	/// </summary>
	[Fact]
	public void Equals_HouseNumbersAgainstOthers_ShouldNotBeEqual()
	{
		var numbers = ReasonArgument.HouseNumbers(["1", "3"]);

		numbers.Equals(ReasonArgument.HouseNumbers(["1", "5"])).Should().BeFalse();
		numbers.Equals((object)ReasonArgument.Raw("1, 3")).Should().BeFalse();
		numbers.Equals((ReasonArgument?)null).Should().BeFalse();
	}
	#endregion

	#region Rules Argument Tests
	/// <summary>
	/// Verifies that the same lines in the same order are equal and share a hash code.
	/// </summary>
	[Fact]
	public void Equals_RulesSameOrder_ShouldBeEqualWithSameHash()
	{
		var first = ReasonArgument.Rules([Line("A"), Line("B")]);
		var second = ReasonArgument.Rules([Line("A"), Line("B")]);

		first.Equals(second).Should().BeTrue();
		first.GetHashCode().Should().Be(second.GetHashCode());
	}

	/// <summary>
	/// Verifies that lines in another order are not equal.
	/// </summary>
	[Fact]
	public void Equals_RulesOtherOrder_ShouldNotBeEqual()
	{
		ReasonArgument.Rules([Line("A"), Line("B")]).Equals(ReasonArgument.Rules([Line("B"), Line("A")])).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that different lines, <see langword="null"/> and another argument type are not equal.
	/// </summary>
	[Fact]
	public void Equals_RulesAgainstOthers_ShouldNotBeEqual()
	{
		var rules = ReasonArgument.Rules([Line("A")]);

		rules.Equals(ReasonArgument.Rules([Line("C")])).Should().BeFalse();
		rules.Equals((object)ReasonArgument.Raw("A")).Should().BeFalse();
		rules.Equals((ReasonArgument?)null).Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates a rule line that covers both sides of the street.
	/// </summary>
	/// <param name="label">The label of the line.</param>
	/// <returns>The line.</returns>
	private static RuleLine Line(string label) => new(label, SideRuleKind.All, string.Empty, SideRuleKind.All, string.Empty);
	#endregion
}
