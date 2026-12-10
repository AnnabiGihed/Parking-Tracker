using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;

namespace ParkingTracker.Domain.Tests.Features.SpotDecisions.ValueObjects.Decisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="SpotDecision"/>: the colour of every verdict and the answers that tell the screen what can help.
///              The words of the verdicts are tested with the formatter that writes them.
/// </summary>
public sealed class SpotDecisionTests
{
	#region Status Tests
	/// <summary>
	/// Verifies the colour of every verdict, as the first version of the app showed them.
	/// </summary>
	/// <param name="verdict">Verdict to test.</param>
	/// <param name="status">The expected colour.</param>
	[Theory]
	[InlineData(Verdict.Free, SpotStatus.Free)]
	[InlineData(Verdict.FreeNow, SpotStatus.Free)]
	[InlineData(Verdict.Pay, SpotStatus.Pay)]
	[InlineData(Verdict.Reserved, SpotStatus.Pay)]
	[InlineData(Verdict.TimeLimited, SpotStatus.Unknown)]
	[InlineData(Verdict.ParkingDisc, SpotStatus.Unknown)]
	[InlineData(Verdict.CheckNumber, SpotStatus.Unknown)]
	[InlineData(Verdict.CheckCard, SpotStatus.Unknown)]
	[InlineData(Verdict.CheckSigns, SpotStatus.Unknown)]
	[InlineData(Verdict.CantVerify, SpotStatus.Unknown)]
	public void Status_ByVerdict_ShouldMatchTheFirstVersion(Verdict verdict, SpotStatus status)
	{
		SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.Offline)).Status.Should().Be(status);
	}
	#endregion

	#region Off Street Tests
	/// <summary>
	/// Verifies that only the answer "can't verify" with the off-street reason is off street.
	/// </summary>
	/// <param name="verdict">The verdict of the decision.</param>
	/// <param name="code">The code of the reason.</param>
	/// <param name="expected">Whether the decision is off street.</param>
	[Theory]
	[InlineData(Verdict.CantVerify, ReasonCode.OffStreet, true)]
	[InlineData(Verdict.CantVerify, ReasonCode.Offline, false)]
	[InlineData(Verdict.CantVerify, ReasonCode.SourceUnreachable, false)]
	[InlineData(Verdict.Pay, ReasonCode.OffStreet, false)]
	[InlineData(Verdict.Free, ReasonCode.FreeZone, false)]
	public void IsOffStreet_ByVerdictAndCode_ShouldBeTrueOnlyForTheOffStreetAnswer(Verdict verdict, ReasonCode code, bool expected)
	{
		SpotDecision.Create(verdict, DecisionReason.Of(code)).IsOffStreet.Should().Be(expected);
	}
	#endregion

	#region Offline Tests
	/// <summary>
	/// Verifies that only the answer "can't verify" with a lost or missing connection is offline.
	/// </summary>
	/// <param name="verdict">The verdict of the decision.</param>
	/// <param name="code">The code of the reason.</param>
	/// <param name="expected">Whether the decision is offline.</param>
	[Theory]
	[InlineData(Verdict.CantVerify, ReasonCode.Offline, true)]
	[InlineData(Verdict.CantVerify, ReasonCode.ConnectionLost, true)]
	[InlineData(Verdict.CantVerify, ReasonCode.OffStreet, false)]
	[InlineData(Verdict.Pay, ReasonCode.Offline, false)]
	public void IsOffline_ByVerdictAndCode_ShouldBeTrueOnlyForTheConnectionAnswers(Verdict verdict, ReasonCode code, bool expected)
	{
		SpotDecision.Create(verdict, DecisionReason.Of(code)).IsOffline.Should().Be(expected);
	}
	#endregion

	#region Factory Tests
	/// <summary>
	/// Verifies that the answer "can't verify" carries the reason and no notes, tariff or reserved space.
	/// </summary>
	[Fact]
	public void CantVerify_WithReason_ShouldCarryItAlone()
	{
		var reason = DecisionReason.Of(ReasonCode.SourceUnreachable);

		var decision = SpotDecision.CantVerify(reason);

		decision.Verdict.Should().Be(Verdict.CantVerify);
		decision.Reason.Should().Be(reason);
		decision.Notes.Should().BeEmpty();
		decision.TariffRule.Should().BeNull();
		decision.ReservedSpace.Should().BeNull();
	}
	#endregion
}
