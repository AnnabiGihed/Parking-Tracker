using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects;
using ParkingTracker.ShadowCompare.Features.Comparison;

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
	/// A side that cannot verify is not comparable, whatever the other says.
	/// </summary>
	/// <param name="upstreamCantVerify">Whether the upstream side cannot verify.</param>
	/// <param name="serverCantVerify">Whether the server side cannot verify.</param>
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[InlineData(true, true)]
	public void Classify_WhenASideCannotVerify_ShouldBeNotComparable(bool upstreamCantVerify, bool serverCantVerify)
	{
		var upstream = View(upstreamCantVerify ? Verdict.CantVerify : Verdict.Pay);
		var server = View(serverCantVerify ? Verdict.CantVerify : Verdict.Free);
		ShadowClassifier.Classify(upstream, server).Should().Be(ComparisonClass.NotComparable);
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
	/// <returns>The view.</returns>
	private static ShadowView View(Verdict verdict = Verdict.Pay, string? zone = "z1", string? tariff = null, string detail = "Rue X", IReadOnlyList<string>? notes = null)
	{
		return new ShadowView(verdict, zone, tariff, detail, notes ?? []);
	}
	#endregion
}
