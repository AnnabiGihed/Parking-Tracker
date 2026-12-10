using ParkingTracker.Domain.Features.SpotDecisions.Services.Texts;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;

namespace ParkingTracker.Domain.Tests.Features.SpotDecisions.Services.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="VerdictWords"/>: the banner words of each verdict, and the title of the parking alert, which
///              puts the verdict first and spells out the pay case.
/// </summary>
public sealed class VerdictWordsTests
{
	#region Title Tests
	/// <summary>
	/// Verifies the banner title of each verdict that needs no zone.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="expected">The title of ui-design.md section 4.1.</param>
	[Theory]
	[InlineData(Verdict.Free, "Free with your card")]
	[InlineData(Verdict.FreeNow, "Free right now")]
	[InlineData(Verdict.TimeLimited, "Free for a limited time")]
	[InlineData(Verdict.Pay, "Pay here")]
	[InlineData(Verdict.Reserved, "Don't park here")]
	[InlineData(Verdict.ParkingDisc, "Use your parking disc")]
	[InlineData(Verdict.CheckNumber, "Check the house number")]
	[InlineData(Verdict.CheckCard, "Check your card")]
	[InlineData(Verdict.CheckSigns, "Follow the signs")]
	[InlineData(Verdict.CantVerify, "Can't check right now")]
	public void TitleOf_Verdict_ShouldGiveTheBannerWords(Verdict verdict, string expected)
	{
		VerdictWords.TitleOf(SpotDecision.Create(verdict, "detail")).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a missing decision is refused.
	/// </summary>
	[Fact]
	public void TitleOf_NullDecision_ShouldThrow()
	{
		var title = () => VerdictWords.TitleOf(null!);

		title.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Alert Title Tests
	/// <summary>
	/// Verifies that the alert for a pay zone says the verdict first and then what happened.
	/// </summary>
	[Fact]
	public void AlertTitleOf_Pay_ShouldSayPayFirst()
	{
		VerdictWords.AlertTitleOf(SpotDecision.Create(Verdict.Pay, "detail")).Should().Be("Pay: you parked in a pay zone");
	}

	/// <summary>
	/// Verifies that every other verdict keeps the words of the banner in the alert.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	[Theory]
	[InlineData(Verdict.Free)]
	[InlineData(Verdict.CheckSigns)]
	[InlineData(Verdict.CantVerify)]
	public void AlertTitleOf_OtherVerdict_ShouldKeepTheBannerWords(Verdict verdict)
	{
		var decision = SpotDecision.Create(verdict, "detail");

		VerdictWords.AlertTitleOf(decision).Should().Be(VerdictWords.TitleOf(decision));
	}
	#endregion
}
