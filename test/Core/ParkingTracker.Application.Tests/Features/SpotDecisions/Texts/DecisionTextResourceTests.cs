using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using ParkingTracker.Application.Resources;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Decisions;
using ParkingTracker.Domain.Features.SpotDecisions.ValueObjects.Reasons;
using ParkingTracker.Domain.Features.Cars.ValueObjects.Timers;
using ParkingTracker.Domain.Features.Zones.Services;

namespace ParkingTracker.Application.Tests.Features.SpotDecisions.Texts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Checks the text files of the decisions and of the timer reminders: every reason code, verdict, reminder kind and
///              reservation type has a text in English, French and Dutch, and the three texts take the same arguments.
/// </summary>
public sealed partial class DecisionTextResourceTests
{
	#region Static Instances
	/// <summary>
	/// The languages with a file of their own.
	/// </summary>
	private static readonly CultureInfo[] Languages = [CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("fr"), CultureInfo.GetCultureInfo("nl")];

	/// <summary>
	/// The note keys of <c>municipalities.json</c>; each names a <c>MunicipalityNote_</c> text.
	/// </summary>
	private static readonly string[] MunicipalityNoteKeys = ["Etterbeek", "SaintJosse", "Uccle", "WolSaintLambert"];
	#endregion

	#region Test Infrastructure
	/// <summary>
	/// Finds the placeholders of a text, such as <c>{0}</c>.
	/// </summary>
	/// <returns>The matcher.</returns>
	[GeneratedRegex(@"\{\d+\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
	private static partial Regex Placeholder();

	/// <summary>
	/// Reads the texts of one file of a language, without the fallback to another language.
	/// </summary>
	/// <param name="manager">The resource manager of the texts.</param>
	/// <param name="culture">The language.</param>
	/// <returns>The texts by key.</returns>
	private static Dictionary<string, string> Read(ResourceManager manager, CultureInfo culture)
	{
		var set = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
		set.Should().NotBeNull($"the file of '{culture.Name}' must exist");
		var texts = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (DictionaryEntry entry in set)
		{
			texts[(string)entry.Key] = (string)entry.Value!;
		}

		return texts;
	}

	/// <summary>
	/// Lists the keys the decision texts must have.
	/// </summary>
	/// <returns>The keys.</returns>
	private static IEnumerable<string> RequiredDecisionKeys()
	{
		foreach (var code in Enum.GetValues<ReasonCode>().Where(code => code != ReasonCode.MunicipalityNote))
		{
			yield return code.ToString();
		}

		foreach (var key in MunicipalityNoteKeys)
		{
			yield return $"MunicipalityNote_{key}";
		}

		foreach (var verdict in Enum.GetValues<Verdict>())
		{
			yield return $"Title_{verdict}";
			yield return $"Banner_{verdict}";
		}

		foreach (var verdict in new[] { Verdict.Free, Verdict.FreeNow, Verdict.TimeLimited, Verdict.Pay, Verdict.Reserved, Verdict.ParkingDisc, Verdict.CheckNumber, Verdict.CantVerify })
		{
			yield return $"Headline_{verdict}";
		}

		foreach (var type in ReservedSpaces.KnownTypes)
		{
			yield return $"Reservation_{type}";
		}
	}

	/// <summary>
	/// Checks that the three files hold the same keys, texts that are not empty, and the same placeholders per key.
	/// </summary>
	/// <param name="manager">The resource manager of the texts.</param>
	/// <param name="required">The keys that must exist.</param>
	private static void AssertComplete(ResourceManager manager, IReadOnlyCollection<string> required)
	{
		var english = Read(manager, Languages[0]);
		foreach (var culture in Languages)
		{
			var texts = Read(manager, culture);
			texts.Keys.Should().BeEquivalentTo(english.Keys, $"'{culture.Name}' and English hold the same keys");
			texts.Keys.Should().Contain(required, $"'{culture.Name}' holds every required key");
			foreach (var (key, text) in texts)
			{
				text.Should().NotBeNullOrWhiteSpace($"{key} in '{culture.Name}'");
				var placeholders = Placeholder().Matches(text).Select(match => match.Value).Order(StringComparer.Ordinal).ToList();
				var expected = Placeholder().Matches(english[key]).Select(match => match.Value).Order(StringComparer.Ordinal).ToList();
				placeholders.Should().Equal(expected, $"{key} in '{culture.Name}' takes the arguments of the English text");
			}
		}
	}
	#endregion

	#region Resource Tests
	/// <summary>
	/// Verifies that the decision texts are complete in the three languages.
	/// </summary>
	[Fact]
	public void DecisionTexts_EveryKey_ShouldExistInEveryLanguageWithTheSamePlaceholders()
	{
		AssertComplete(DecisionTexts.ResourceManager, RequiredDecisionKeys().ToList());
	}

	/// <summary>
	/// Verifies that the timer texts are complete in the three languages.
	/// </summary>
	[Fact]
	public void TimerTexts_EveryReminderKind_ShouldExistInEveryLanguageWithTheSamePlaceholders()
	{
		AssertComplete(TimerTexts.ResourceManager, [.. Enum.GetNames<ReminderKind>(), "WithStreet"]);
	}

	/// <summary>
	/// Verifies that the French and Dutch texts are translations, not copies of the English ones.
	/// </summary>
	[Fact]
	public void DecisionTexts_FrenchAndDutch_ShouldDifferFromEnglishForMostTexts()
	{
		var english = Read(DecisionTexts.ResourceManager, Languages[0]);

		foreach (var culture in Languages.Skip(1))
		{
			var texts = Read(DecisionTexts.ResourceManager, culture);
			var same = english.Keys.Count(key => string.Equals(texts[key], english[key], StringComparison.Ordinal));

			same.Should().BeLessThan(english.Count / 5, $"'{culture.Name}' must be translated");
		}
	}
	#endregion
}
