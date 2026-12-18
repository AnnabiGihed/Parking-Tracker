using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Features.SpotCheck.Status;
using ParkingTracker.ViewModels.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.ViewModels.Tests.Features.SpotCheck;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="SpotStatusPresenter"/>: the title, icon and tone of each verdict, when the tariff and
///              the actions show, and the chips.
/// </summary>
public sealed class SpotStatusPresenterTests
{
	#region Verdict Tests
	/// <summary>
	/// Verifies the title, the icon and the tone of each verdict, following the table of ui-design.md section 4.1.
	/// </summary>
	/// <param name="verdict">The verdict.</param>
	/// <param name="title">The expected title.</param>
	/// <param name="icon">The expected icon.</param>
	/// <param name="tone">The expected tone.</param>
	[Theory]
	[InlineData(Verdict.Free, "Free with your card", "check", "free")]
	[InlineData(Verdict.FreeNow, "Free right now", "check", "free")]
	[InlineData(Verdict.TimeLimited, "Free for a limited time", "timer", "free")]
	[InlineData(Verdict.Pay, "Pay here", "euro", "pay")]
	[InlineData(Verdict.Reserved, "Don't park here", "block", "pay")]
	[InlineData(Verdict.ParkingDisc, "Use your parking disc", "timer", "check")]
	[InlineData(Verdict.CheckNumber, "Check the house number", "warning", "check")]
	[InlineData(Verdict.CheckCard, "Check your card", "warning", "check")]
	[InlineData(Verdict.CheckSigns, "Follow the signs", "warning", "check")]
	[InlineData(Verdict.CantVerify, "Can't check right now", "cloud-off", "unknown")]
	public void Present_Verdict_ShouldGiveTitleIconAndTone(Verdict verdict, string title, string icon, string tone)
	{
		var view = SpotStatusPresenter.Present(SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable)));

		view.Title.Should().Be(title);
		view.IconName.Should().Be(icon);
		view.ColourKey.Should().Be(tone);
		view.Detail.Should().Be("The street list of your sector is not available.");
		view.IsIdle.Should().BeFalse();
	}

	/// <summary>
	/// Verifies that every verdict of the Domain has a tone, an icon and a title, so that a new verdict cannot reach the banner unstyled, and
	/// that "can't verify" is never green.
	/// </summary>
	/// <param name="verdict">Each value of <see cref="Verdict"/>.</param>
	[Theory]
	[MemberData(nameof(AllVerdicts))]
	public void Present_EveryVerdict_ShouldHaveAKnownToneIconAndTitle(Verdict verdict)
	{
		var view = SpotStatusPresenter.Present(SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable)));

		view.ColourKey.Should().BeOneOf(SpotStatusView.FreeTone, SpotStatusView.PayTone, SpotStatusView.CheckTone, SpotStatusView.UnknownTone);
		view.IconName.Should().NotBeNullOrWhiteSpace().And.NotBe("help");
		view.Title.Should().NotBeNullOrWhiteSpace().And.NotBe(view.Title.ToUpperInvariant(), "the titles are in sentence case");
		string.Equals(view.ColourKey, SpotStatusView.UnknownTone, StringComparison.Ordinal).Should().Be(verdict == Verdict.CantVerify);
	}

	/// <summary>
	/// Verifies the "until" line where the decision carries the information, and no line where it does not.
	/// </summary>
	[Fact]
	public void Present_Until_ShouldCarryPaidHoursLimitAndSignsAdvice()
	{
		var rule = new ParkingRule(ZoneType.Payable, null, new HashSet<DayOfWeek> { DayOfWeek.Monday, DayOfWeek.Tuesday }, "09:00", "18:00", false, 3m, null, 120, null);
		var surface = new ZoneSurface("1", "Avenue Louise", "Louizalaan", "IXELLES", 1, null, new SurfaceShape([]));
		SpotDecision At(Verdict verdict) => SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable), new ZoneReading(surface, rule, null));

		var limited = SpotStatusPresenter.Present(At(Verdict.TimeLimited));
		limited.Title.Should().Be("Free for 2 h");
		limited.Until.Should().Be("Limit 2 h");
		SpotStatusPresenter.Present(At(Verdict.Pay)).Until.Should().StartWith("Paid hours: ").And.Contain("09:00–18:00");
		SpotStatusPresenter.Present(At(Verdict.ParkingDisc)).Until.Should().Be("Disc limit 2 h");
		SpotStatusPresenter.Present(At(Verdict.CantVerify)).Until.Should().Be("Read the street signs to be sure");
		SpotStatusPresenter.Present(At(Verdict.CheckCard)).Until.Should().BeNull();
		SpotStatusPresenter.Present(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable))).Until.Should().BeNull("a decision without a rule carries no hours");
	}

	/// <summary>
	/// Verifies that the freshness is written only when the moment of the check is given, and that it says live for a zone.
	/// </summary>
	[Fact]
	public void Present_Freshness_ShouldBeShownOnlyWhenTheCheckTimeIsKnown()
	{
		SpotStatusPresenter.Present(UiFixture.InZone(Verdict.Pay)).Freshness.Should().BeNull();
		SpotStatusPresenter.Present(UiFixture.InZone(Verdict.Pay), UiFixture.Start).Freshness.Should().Be("Live · 10:00");
		SpotStatusPresenter.Present(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SourceUnreachable)), UiFixture.Start).Freshness.Should().Be("Checked · 10:00");
	}

	/// <summary>
	/// Verifies that a check that failed for lack of a network says so, never guesses free, and offers "Try again"; other failures do not.
	/// </summary>
	/// <param name="code">The reason of the answer.</param>
	/// <param name="retry">Whether "Try again" is expected.</param>
	[Theory]
	[InlineData(ReasonCode.Offline, true)]
	[InlineData(ReasonCode.ConnectionLost, true)]
	[InlineData(ReasonCode.SourceUnreachable, false)]
	public void Present_CantVerify_ShouldOfferTryAgainOnlyForALostNetwork(ReasonCode code, bool retry)
	{
		var view = SpotStatusPresenter.Present(SpotDecision.CantVerify(DecisionReason.Of(code)));

		view.ColourKey.Should().Be("unknown");
		view.CanRetry.Should().Be(retry);
		view.Detail.Should().Be(retry ? "No connection. The app never guesses free." : "Could not reach parking.brussels.");
	}

	/// <summary>
	/// Verifies the invitation and the checking state of the banner.
	/// </summary>
	[Fact]
	public void IdleAndChecking_ShouldUseTheUnknownToneWithTheirTitles()
	{
		SpotStatusView.Idle.Title.Should().Be("Find a spot");
		SpotStatusView.Idle.ColourKey.Should().Be("unknown");
		SpotStatusView.Idle.IsIdle.Should().BeTrue();
		var checking = SpotStatusView.Checking("Reading.");
		checking.Title.Should().Be("Checking this spot");
		checking.ColourKey.Should().Be("unknown");
		checking.IsBusy.Should().BeTrue();
	}

	/// <summary>
	/// Gets every value of <see cref="Verdict"/> as test data.
	/// </summary>
	public static TheoryData<Verdict> AllVerdicts => new(Enum.GetValues<Verdict>());

	/// <summary>
	/// Verifies that the tariff shows for a paid answer and for "free now", but not for a spot that is free for the user.
	/// </summary>
	[Fact]
	public void Present_Tariff_ShouldShowForPayAndFreeNowOnly()
	{
		static SpotDecision With(Verdict verdict) => SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable)) with { TariffRule = new ParkingRule(ZoneType.Payable, null, new HashSet<DayOfWeek> { DayOfWeek.Monday }, null, null, false, 3m, null, null, null) };

		SpotStatusPresenter.Present(With(Verdict.Pay)).Tariff.Should().Be("€3,00/h · Mon");
		SpotStatusPresenter.Present(With(Verdict.FreeNow)).Tariff.Should().Be("€3,00/h · Mon");
		SpotStatusPresenter.Present(With(Verdict.Free)).Tariff.Should().BeNull();
	}

	/// <summary>
	/// Verifies that "I parked here" is offered for a free spot, and the payment applications for a paid spot in a zone that is not a reserved space.
	/// </summary>
	[Fact]
	public void Present_Actions_ShouldOfferParkedHereWhenFreeAndPayAppsWhenPaid()
	{
		var reserved = UiFixture.InZone(Verdict.Pay) with { ReservedSpace = new ReservedSpace(new(50.8, 4.3), 5) };

		SpotStatusPresenter.Present(UiFixture.InZone(Verdict.Free)).ShowParkedHere.Should().BeTrue();
		SpotStatusPresenter.Present(UiFixture.InZone(Verdict.Pay)).ShowPayApps.Should().BeTrue();
		SpotStatusPresenter.Present(reserved).ShowPayApps.Should().BeFalse();
		SpotStatusPresenter.Present(SpotDecision.Create(Verdict.Pay, DecisionReason.Of(ReasonCode.SectorListUnavailable))).ShowPayApps.Should().BeFalse();
	}
	#endregion

	#region Tone Tests
	/// <summary>
	/// Verifies that the tone given for the chips of the Places tab is the tone of the banner for every verdict.
	/// </summary>
	/// <param name="verdict">Each value of <see cref="Verdict"/>.</param>
	[Theory]
	[MemberData(nameof(AllVerdicts))]
	public void ToneOf_EveryVerdict_ShouldBeTheToneOfTheBanner(Verdict verdict)
	{
		var decision = SpotDecision.Create(verdict, DecisionReason.Of(ReasonCode.SectorListUnavailable));

		SpotStatusPresenter.ToneOf(decision).Should().Be(SpotStatusPresenter.Present(decision).ColourKey);
	}
	#endregion

	#region Chip Tests
	/// <summary>
	/// Verifies the chips of a live answer for the user's position: live time, position with accuracy rounded, and the zone.
	/// </summary>
	[Fact]
	public void Chips_LiveAnswerForMe_ShouldShowTimePositionAndZone()
	{
		var chips = SpotStatusPresenter.Chips(UiFixture.InZone(Verdict.Pay), CheckSource.Me, 12.5, UiFixture.Start);

		chips.Select(chip => chip.Text).Should().Equal("Live · 10:00:00", "My position ±13 m", "red zone · Ixelles");
		chips[0].Kind.Should().Be(ChipKind.Live);
		chips[2].ColourHex.Should().Be("#7f1d1d");
	}

	/// <summary>
	/// Verifies the chips of an answer without a zone for a pin.
	/// </summary>
	[Fact]
	public void Chips_AnswerWithoutZoneForPin_ShouldShowCheckedAndPin()
	{
		var chips = SpotStatusPresenter.Chips(SpotDecision.CantVerify(DecisionReason.Of(ReasonCode.SourceUnreachable)), CheckSource.Pin, null, UiFixture.Start);

		chips.Select(chip => chip.Text).Should().Equal("Checked · 10:00:00", "Pin");
		chips[0].Kind.Should().Be(ChipKind.Plain);
	}
	#endregion
}
