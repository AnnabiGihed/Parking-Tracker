using System.Globalization;
using ParkingTracker.Application.Features.SpotDecisions.Texts;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.ZoneReadings;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Features.SpotCheck.Status;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Turns a spot decision into what the verdict banner and the chips show: the tone, icon and sentence-case title of each
///              verdict (ui-design.md section 4.1), the "until" line where the decision carries the information, and the freshness.
///              Pure code: the decision logic stays in the Domain.
/// </summary>
public static class SpotStatusPresenter
{
	#region Constants
	/// <summary>
	/// The colour of a zone chip when the zone colour is not known.
	/// </summary>
	private const string UnknownZoneColour = "#94a3b8";
	#endregion

	#region Static Instances
	/// <summary>
	/// The colour of the dot of each zone colour code.
	/// </summary>
	private static readonly Dictionary<int, string> ZoneColours = new()
	{
		[0] = "#0d9488",
		[1] = "#7f1d1d",
		[2] = "#f97316",
		[3] = "#94a3b8",
		[4] = "#22c55e",
		[5] = "#2563eb",
		[6] = "#a855f7",
		[9] = "#0f766e",
	};
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the banner for a decision.
	/// </summary>
	/// <param name="decision">The decision from the Domain.</param>
	/// <param name="now">The moment on the clock of the device the answer was read, or <see langword="null"/> when it is not known; then no freshness is shown.</param>
	/// <returns>The view of the banner.</returns>
	public static SpotStatusView Present(SpotDecision decision, DateTimeOffset? now = null)
	{
		ArgumentNullException.ThrowIfNull(decision);
		var culture = CultureInfo.CurrentUICulture;
		var look = LookOf(decision, culture);
		var isFree = decision.Status == SpotStatus.Free;
		var tariff = DecisionTextFormatter.Tariff(decision, culture);
		var showTariff = tariff is not null && (!isFree || decision.Verdict == Verdict.FreeNow);
		var detail = decision.IsOffline ? SpotCheckTexts.OfflineWhy : DecisionTextFormatter.Detail(decision, culture);
		return new SpotStatusView(
			look.Title,
			look.Icon,
			detail,
			look.Tone,
			DecisionTextFormatter.Notes(decision, culture),
			showTariff ? tariff : null,
			isFree,
			decision.Status == SpotStatus.Pay && decision.Zone is not null && decision.ReservedSpace is null,
			false,
			UntilOf(decision, culture),
			now is { } moment ? FreshnessText(decision, moment) : null,
			CanRetry: decision.IsOffline);
	}

	/// <summary>
	/// Gets the headline of a decision, as saved with a parked car.
	/// </summary>
	/// <param name="decision">The decision from the Domain.</param>
	/// <returns>The headline, for example <c>Free for you here</c>.</returns>
	public static string HeadlineOf(SpotDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return DecisionTextFormatter.Headline(decision, CultureInfo.CurrentUICulture);
	}

	/// <summary>
	/// Builds the chips under the status block: when and how the answer was read, where the position came from, and the zone.
	/// </summary>
	/// <param name="decision">The decision from the Domain.</param>
	/// <param name="source">Whether the place is the user's position or a pin.</param>
	/// <param name="accuracyMetres">The accuracy of the position in metres, or <see langword="null"/>.</param>
	/// <param name="now">The moment on the clock of the device, written on the first chip.</param>
	/// <returns>The chips, in the order they are shown.</returns>
	public static IReadOnlyList<StatusChip> Chips(SpotDecision decision, CheckSource source, double? accuracyMetres, DateTimeOffset now)
	{
		ArgumentNullException.ThrowIfNull(decision);
		var live = decision.Zone is not null;
		List<StatusChip> chips = [new(ResourceText.Format(live ? SpotCheckTexts.ChipLiveAt : SpotCheckTexts.ChipCheckedAt, ClockText.Time(now)), "live", live ? ChipKind.Live : ChipKind.Plain)];
		chips.Add(SourceChip(source, accuracyMetres));
		if (decision.Zone is { } zone)
		{
			chips.Add(ZoneChip(zone));
		}

		return chips;
	}

	/// <summary>
	/// Gets the tone of a decision, which is also the CSS class of the banner and of the verdict chips of the Places tab.
	/// </summary>
	/// <param name="decision">The decision from the Domain.</param>
	/// <returns>One of <see cref="SpotStatusView.FreeTone"/>, <see cref="SpotStatusView.PayTone"/>, <see cref="SpotStatusView.CheckTone"/> and <see cref="SpotStatusView.UnknownTone"/>.</returns>
	public static string ToneOf(SpotDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);
		return LookOf(decision, CultureInfo.CurrentUICulture).Tone;
	}

	/// <summary>
	/// Builds the chip shown while a check is running.
	/// </summary>
	/// <param name="text">What the app is waiting for.</param>
	/// <returns>The chip with a spinner.</returns>
	public static StatusChip Busy(string text) => new(text, string.Empty, ChipKind.Busy);
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the chip that says where the position came from.
	/// </summary>
	/// <param name="source">Whether the place is the user's position or a pin.</param>
	/// <param name="accuracyMetres">The accuracy of the position in metres, or <see langword="null"/>.</param>
	/// <returns>The source chip.</returns>
	private static StatusChip SourceChip(CheckSource source, double? accuracyMetres)
	{
		if (source == CheckSource.Pin)
		{
			return new StatusChip(SpotCheckTexts.ChipPin, "pin", ChipKind.Plain);
		}

		var accuracy = accuracyMetres is { } metres ? string.Create(CultureInfo.InvariantCulture, $" ±{Math.Round(metres, MidpointRounding.AwayFromZero)} m") : string.Empty;
		return new StatusChip(SpotCheckTexts.MyPosition + accuracy, "navigation", ChipKind.Plain);
	}

	/// <summary>
	/// Gets the tone, icon and title of the verdict of a decision, following the table of ui-design.md section 4.1.
	/// </summary>
	/// <param name="decision">The decision from the Domain.</param>
	/// <param name="culture">The language of the title.</param>
	/// <returns>How the verdict looks on the banner.</returns>
	private static VerdictLook LookOf(SpotDecision decision, CultureInfo culture) => decision.Verdict switch
	{
		Verdict.Free or Verdict.FreeNow => new VerdictLook(SpotStatusView.FreeTone, "check", DecisionTextFormatter.BannerTitle(decision, culture)),
		Verdict.TimeLimited => new VerdictLook(SpotStatusView.FreeTone, "timer", DecisionTextFormatter.BannerTitle(decision, culture)),
		Verdict.Pay => new VerdictLook(SpotStatusView.PayTone, "euro", DecisionTextFormatter.BannerTitle(decision, culture)),
		Verdict.Reserved => new VerdictLook(SpotStatusView.PayTone, "block", DecisionTextFormatter.BannerTitle(decision, culture)),
		Verdict.ParkingDisc => new VerdictLook(SpotStatusView.CheckTone, "timer", DecisionTextFormatter.BannerTitle(decision, culture)),
		Verdict.CheckNumber or Verdict.CheckCard or Verdict.CheckSigns => new VerdictLook(SpotStatusView.CheckTone, "warning", DecisionTextFormatter.BannerTitle(decision, culture)),
		_ => new VerdictLook(SpotStatusView.UnknownTone, "cloud-off", DecisionTextFormatter.BannerTitle(decision, culture)),
	};

	/// <summary>
	/// Gets the "until" line where the decision carries the information: the paid hours, or the time limit.
	/// </summary>
	/// <param name="decision">The decision from the Domain.</param>
	/// <param name="culture">The language of the weekday names and durations.</param>
	/// <returns>The line, or <see langword="null"/> when the decision does not carry it.</returns>
	private static string? UntilOf(SpotDecision decision, CultureInfo culture)
	{
		var rule = decision.Zone?.Rule;
		var paidHours = rule is { PaidDays.Count: > 0 } ? ResourceText.Format(SpotCheckTexts.UntilPaidHours, DecisionTextFormatter.Schedule(rule, culture)) : null;
		return decision.Verdict switch
		{
			Verdict.Free or Verdict.FreeNow or Verdict.Pay => paidHours,
			Verdict.TimeLimited => DecisionTextFormatter.Minutes(MaxStayOf(decision), culture) is { } limit ? ResourceText.Format(SpotCheckTexts.UntilLimit, limit) : null,
			Verdict.ParkingDisc => DecisionTextFormatter.Minutes(MaxStayOf(decision), culture) is { } limit ? ResourceText.Format(SpotCheckTexts.UntilDiscLimit, limit) : null,
			Verdict.CantVerify => SpotCheckTexts.ReadStreetSigns,
			_ => null,
		};
	}

	/// <summary>
	/// Gets the maximum stay of the zone of a decision.
	/// </summary>
	/// <param name="decision">The decision from the Domain.</param>
	/// <returns>The maximum stay in minutes, or <see langword="null"/> when none is known.</returns>
	private static int? MaxStayOf(SpotDecision decision) => decision.Zone?.Rule?.MaxTime;

	/// <summary>
	/// Writes when the answer was read: live when it comes from a zone found just now, the time of the check otherwise.
	/// </summary>
	/// <param name="decision">The decision from the Domain.</param>
	/// <param name="now">The moment the answer was read.</param>
	/// <returns>For example <c>Live · 14:05</c> or <c>Checked · 14:05</c>.</returns>
	private static string FreshnessText(SpotDecision decision, DateTimeOffset now)
	{
		return ResourceText.Format(decision.Zone is not null ? SpotCheckTexts.ChipLiveAt : SpotCheckTexts.ChipCheckedAt, ClockText.ShortTime(now));
	}

	/// <summary>
	/// Builds the chip of the zone: its colour name and the municipality in lower case with a capital first letter.
	/// </summary>
	/// <param name="zone">The zone the place is in.</param>
	/// <returns>The zone chip.</returns>
	private static StatusChip ZoneChip(ZoneReading zone)
	{
		var municipality = zone.Surface.Municipality.ToLowerInvariant();
		var capitalised = municipality.Length == 0 ? municipality : char.ToUpperInvariant(municipality[0]) + municipality[1..];
		var colour = zone.Surface.ColourCode is { } code && ZoneColours.TryGetValue(code, out var known) ? known : UnknownZoneColour;
		return new StatusChip($"{DecisionTextFormatter.ZoneName(zone.Surface.ColourCode, CultureInfo.CurrentUICulture)} · {capitalised}", string.Empty, ChipKind.Zone, colour);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : How a verdict looks on the banner.
	/// </summary>
	/// <param name="Tone">The tone and CSS class of the banner.</param>
	/// <param name="Icon">The name of the icon.</param>
	/// <param name="Title">The title in sentence case.</param>
	private sealed record VerdictLook(string Tone, string Icon, string Title);
	#endregion
}
