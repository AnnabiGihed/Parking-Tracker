using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.ShadowCompare.Features.Comparison;
using ParkingTracker.ShadowCompare.Features.Engines;

namespace ParkingTracker.ShadowCompare.Tests.Features;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Proves every class of <see cref="ShadowClassifier"/> and the masking of failure messages in <see cref="ShadowView"/>.
/// </summary>
public sealed class ShadowClassifierTests
{
	#region Tests
	/// <summary>
	/// Two equal views are the same.
	/// </summary>
	[Fact]
	public void Classify_WithEqualViews_ShouldBeSame()
	{
		ShadowClassifier.Classify(View(), View()).Should().Be(ComparisonClass.Same);
	}

	/// <summary>
	/// Only the notes differ: a lag.
	/// </summary>
	[Fact]
	public void Classify_WhenOnlyTheNotesDiffer_ShouldBeLag()
	{
		ShadowClassifier.Classify(View(), View(notes: ["Works nearby"])).Should().Be(ComparisonClass.Lag);
	}

	/// <summary>
	/// A side that cannot verify because a source failed is not comparable, whatever the other says.
	/// </summary>
	/// <param name="upstreamCantVerify">Whether the upstream side cannot verify because of a source.</param>
	/// <param name="serverCantVerify">Whether the server side cannot verify because of a source.</param>
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public void Classify_WhenASideCannotVerifyBecauseOfASource_ShouldBeNotComparable(bool upstreamCantVerify, bool serverCantVerify)
	{
		var upstream = upstreamCantVerify ? View(Verdict.CantVerify, sourceFailed: true) : View(Verdict.Pay);
		var server = serverCantVerify ? View(Verdict.CantVerify, sourceFailed: true) : View(Verdict.Free);
		ShadowClassifier.Classify(upstream, server).Should().Be(ComparisonClass.NotComparable);
	}

	/// <summary>
	/// Both sides cannot verify for the same reason in the question (no card) and no source failed: the answers agree.
	/// </summary>
	[Fact]
	public void Classify_WhenBothCannotVerifyForTheSameQuestionReason_ShouldBeSame()
	{
		var noCard = View(Verdict.CantVerify, zone: null, detail: "Add your residents' parking card first");

		ShadowClassifier.Classify(noCard, noCard).Should().Be(ComparisonClass.Same);
	}

	/// <summary>
	/// One side cannot verify without any source failure while the other answers: a real difference.
	/// </summary>
	[Fact]
	public void Classify_WhenOneSideCannotVerifyWithoutASourceFailure_ShouldBeDifferent()
	{
		ShadowClassifier.Classify(View(Verdict.CantVerify), View(Verdict.Pay)).Should().Be(ComparisonClass.Different);
	}

	/// <summary>
	/// A source failure on a side that still answers does not make the pair not comparable.
	/// </summary>
	[Fact]
	public void Classify_WhenASourceFailedButTheSideAnswered_ShouldCompareTheAnswers()
	{
		ShadowClassifier.Classify(View(sourceFailed: true), View()).Should().Be(ComparisonClass.Same);
	}

	/// <summary>
	/// A different verdict, zone, tariff or detail is a difference, even when the notes differ too.
	/// </summary>
	[Fact]
	public void Classify_WhenTheAnswerDiffers_ShouldBeDifferent()
	{
		ShadowClassifier.Classify(View(), View(Verdict.Free)).Should().Be(ComparisonClass.Different);
		ShadowClassifier.Classify(View(), View(zone: "z2")).Should().Be(ComparisonClass.Different);
		ShadowClassifier.Classify(View(), View(tariff: "1 EUR")).Should().Be(ComparisonClass.Different);
		ShadowClassifier.Classify(View(), View(detail: "other", notes: ["x"])).Should().Be(ComparisonClass.Different);
	}

	/// <summary>
	/// The view of an answer records whether the engine met a source failure.
	/// </summary>
	[Fact]
	public void From_ShouldRecordWhetherASourceFailed()
	{
		var decision = SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SourceUnreachable));

		ShadowView.From(new EngineAnswer(decision, ["down"]), ["down"]).CannotVerifyBecauseOfASource.Should().BeTrue();
		ShadowView.From(new EngineAnswer(decision, []), []).CannotVerifyBecauseOfASource.Should().BeFalse();
	}

	/// <summary>
	/// The messages of failures are replaced, longest first, so the wording of an engine never counts as a difference.
	/// </summary>
	[Fact]
	public void Normalise_ShouldReplaceTheFailureMessages()
	{
		var text = ShadowView.Normalise("Could not reach X (parking.brussels HTTP 500).", ["parking.brussels HTTP 500", "parking.brussels"]);
		text.Should().Be($"Could not reach X ({ShadowView.FailurePlaceholder}).");
		ShadowView.Normalise(null, ["a"]).Should().BeNull();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Makes a view.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="zone">The zone identifier.</param>
	/// <param name="tariff">The tariff.</param>
	/// <param name="detail">The detail.</param>
	/// <param name="notes">The notes.</param>
	/// <param name="sourceFailed">Whether a source of the engine failed.</param>
	/// <returns>The view.</returns>
	private static ShadowView View(Verdict verdict = Verdict.Pay, string? zone = "z1", string? tariff = null, string detail = "Rue X", IReadOnlyList<string>? notes = null, bool sourceFailed = false)
	{
		return new ShadowView(verdict, zone, tariff, detail, notes ?? [], sourceFailed);
	}
	#endregion
}
