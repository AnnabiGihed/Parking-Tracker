using System.Text.Json;
using ParkingTracker.Backend.Application.Features.CarSharing.Services;
using ParkingTracker.Contracts.Features.CarSharing;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.Domain.Features.Zones.ValueObjects.Surfaces;

namespace ParkingTracker.Backend.Application.Tests.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of the answer for the second person of a car (ADR-0058): nothing from a reason reaches it, and "check your
///              card" is given as "check the signs".
/// </summary>
public sealed class CarAnswerMapperTests
{
	#region Constants
	/// <summary>
	/// Values from the owner's card, as a reason could name them.
	/// </summary>
	private const string Sector = "SECRET-SECTOR";

	/// <summary>
	/// The municipality of the card.
	/// </summary>
	private const string Municipality = "SECRET-MUNICIPALITY";

	/// <summary>
	/// The number of the card.
	/// </summary>
	private const string Number = "SECRET-NUMBER";

	/// <summary>
	/// The plate of the card.
	/// </summary>
	private const string Plate = "SECRET-PLATE";

	/// <summary>
	/// A date of the card.
	/// </summary>
	private const string CardDate = "2031-07-19";
	#endregion

	#region Static Instances
	/// <summary>
	/// When the car was parked.
	/// </summary>
	private static readonly DateTimeOffset ParkedAt = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Gives every reason code.
	/// </summary>
	/// <returns>The codes.</returns>
	public static TheoryData<ReasonCode> Codes() => [.. Enum.GetValues<ReasonCode>()];

	/// <summary>
	/// Builds a reason whose arguments name the card.
	/// </summary>
	/// <param name="code">The code.</param>
	/// <returns>The reason.</returns>
	private static DecisionReason Telling(ReasonCode code)
	{
		return DecisionReason.Of(code, ReasonArgument.Raw(Sector), ReasonArgument.Raw(Municipality), ReasonArgument.Date(CardDate), ReasonArgument.Raw(Number), ReasonArgument.Raw(Plate));
	}
	#endregion

	#region Leak Tests
	/// <summary>
	/// Verifies that no reason, whatever its code, puts its code or its arguments into the answer.
	/// </summary>
	/// <param name="code">The code.</param>
	[Theory]
	[MemberData(nameof(Codes))]
	public void ToResponse_AnyReason_ShouldNotLeakIt(ReasonCode code)
	{
		var decision = new SpotDecision(Verdict.Pay, Telling(code), [Telling(code)], null, null, null);

		var answer = CarAnswerMapper.ToResponse(decision, ParkedAt, ParkedAt);
		var text = JsonSerializer.Serialize(answer, JsonSerializerOptions.Web);

		text.Should().NotContain("SECRET").And.NotContain(CardDate);
		answer.Cautions.Should().BeSubsetOf([CarAnswerCautions.Roadworks, CarAnswerCautions.RoadworksUnknown, CarAnswerCautions.ReservedSpaceNearby]);
		JsonElement.Parse(text).EnumerateObject().Select(property => property.Name)
			.Should().Equal("parkedAt", "decidedAt", "verdict", "paidHoursVerdict", "rule", "cautions");
	}
	#endregion

	#region Mapping Tests
	/// <summary>
	/// Verifies that "check your card" becomes "check the signs" in both verdicts.
	/// </summary>
	[Fact]
	public void ToResponse_CheckCard_ShouldSayCheckSigns()
	{
		var now = SpotDecision.Create(Verdict.CheckCard, Telling(ReasonCode.PlaceWithReason));
		var later = now with { Verdict = Verdict.FreeNow, PaidHoursVerdict = Verdict.CheckCard };

		CarAnswerMapper.ToResponse(now, ParkedAt, ParkedAt).Verdict.Should().Be("CheckSigns");
		CarAnswerMapper.ToResponse(later, ParkedAt, ParkedAt).PaidHoursVerdict.Should().Be("CheckSigns");
	}

	/// <summary>
	/// Verifies that the tariff of the street is given, and not when the rule could not be read.
	/// </summary>
	/// <param name="ruleError">Why the rule could not be read, or <see langword="null"/>.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("parking rules unavailable")]
	public void ToResponse_Rule_ShouldBeGivenUnlessItCouldNotBeRead(string? ruleError)
	{
		var rule = new ParkingRule(ZoneType.Payable, "zone", new HashSet<DayOfWeek> { DayOfWeek.Sunday, DayOfWeek.Monday }, "09:00", "18:00", false, 2m, 15, 120, 25m);
		var decision = SpotDecision.Create(Verdict.Pay, Telling(ReasonCode.PayZone)) with { TariffRule = rule };
		if (ruleError is not null)
		{
			var zone = new ZoneReading(null!, null, ruleError); // null on purpose: the surface is not read once the rule failed
			decision = decision with { Zone = zone };
		}

		var answer = CarAnswerMapper.ToResponse(decision, ParkedAt, ParkedAt);

		if (ruleError is null)
		{
			answer.Rule!.PaidDays.Should().Equal("Monday", "Sunday");
			answer.Rule.EndHour.Should().Be("18:00");
		}
		else
		{
			answer.Rule.Should().BeNull();
		}
	}

	/// <summary>
	/// Verifies that the three cautions are taken from the notes, each once.
	/// </summary>
	[Fact]
	public void ToResponse_Notes_ShouldGiveEachCautionOnce()
	{
		var decision = SpotDecision.Create(Verdict.Pay, Telling(ReasonCode.PayZone)) with
		{
			Notes = [Telling(ReasonCode.ReservedSpaceNearby), Telling(ReasonCode.Roadworks), Telling(ReasonCode.Roadworks), Telling(ReasonCode.RoadworksUnreachable)],
		};

		CarAnswerMapper.ToResponse(decision, ParkedAt, ParkedAt).Cautions.Should()
			.Equal(CarAnswerCautions.Roadworks, CarAnswerCautions.RoadworksUnknown, CarAnswerCautions.ReservedSpaceNearby);
	}
	#endregion
}
