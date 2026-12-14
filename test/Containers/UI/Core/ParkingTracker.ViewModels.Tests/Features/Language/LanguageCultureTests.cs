using System.Globalization;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using ParkingTracker.ViewModels.Features.Language;

namespace ParkingTracker.ViewModels.Tests.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="LanguageCulture"/>: the UI culture is the language, the formatting culture the Belgian one, and a
///              system without a Belgian culture (Android ICU data without <c>en-BE</c>) gets a nearby culture instead of the invariant one.
///              The tests that change the cultures of the process run alone and put them back.
/// </summary>
[Collection(ProcessCulturesDefinition.Name)]
public sealed class LanguageCultureTests
{
	#region Apply Tests
	/// <summary>
	/// Verifies that applying a language sets the UI culture and the Belgian formatting culture for the threads of the process.
	/// </summary>
	/// <param name="code">The language code.</param>
	/// <param name="nearby">The nearby culture that is acceptable where the system has no Belgian one.</param>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Theory]
	[InlineData("fr", "fr-FR")]
	[InlineData("nl", "nl-NL")]
	[InlineData("en", "en-GB")]
	public async Task Apply_ShouldSetTheUiAndFormattingCulturesOfNewThreads(string code, string nearby)
	{
		var previousUi = CultureInfo.DefaultThreadCurrentUICulture;
		var previousFormatting = CultureInfo.DefaultThreadCurrentCulture;
		try
		{
			LanguageCulture.Apply(AppLanguage.Parse(code).Value);

			// The test assembly sets the UI culture of its own threads, which would flow into the task: the defaults are what is checked.
			Task<(string, string)> read;
			using (ExecutionContext.SuppressFlow())
			{
				read = Task.Run(() => (CultureInfo.CurrentUICulture.Name, CultureInfo.CurrentCulture.TwoLetterISOLanguageName));
			}

			var (ui, formatting) = await read;
			ui.Should().Be(code);
			formatting.Should().Be(code);
			CultureInfo.DefaultThreadCurrentCulture!.Name.Should().BeOneOf($"{code}-BE", nearby);
		}
		finally
		{
			CultureInfo.DefaultThreadCurrentUICulture = previousUi;
			CultureInfo.DefaultThreadCurrentCulture = previousFormatting;
		}
	}

	/// <summary>
	/// Verifies that a missing language is rejected.
	/// </summary>
	[Fact]
	public void Apply_Null_ShouldThrowArgumentNullException()
	{
		var act = () => LanguageCulture.Apply(null!); // null on purpose: proves the guard clause rejects it

		act.Should().Throw<ArgumentNullException>();
	}
	#endregion

	#region Fallback Tests
	/// <summary>
	/// Verifies that a system that throws for the Belgian culture, or answers with a neutral or invariant one, gets the nearby culture.
	/// </summary>
	/// <param name="code">The language code.</param>
	/// <param name="nearby">The name of the nearby culture.</param>
	/// <param name="answer">How the system answers for the Belgian culture: <c>throw</c>, <c>neutral</c> or <c>invariant</c>.</param>
	[Theory]
	[InlineData("en", "en-GB", "throw")]
	[InlineData("en", "en-GB", "neutral")]
	[InlineData("en", "en-GB", "invariant")]
	[InlineData("fr", "fr-FR", "throw")]
	[InlineData("nl", "nl-NL", "throw")]
	public void FormattingCultureOf_NoBelgianCulture_ShouldUseTheNearbyOne(string code, string nearby, string answer)
	{
		CultureInfo Resolve(string name)
		{
			if (!string.Equals(name, $"{code}-BE", StringComparison.Ordinal))
			{
				return CultureInfo.GetCultureInfo(name);
			}

			return answer switch
			{
				"neutral" => CultureInfo.GetCultureInfo(code),
				"invariant" => CultureInfo.InvariantCulture,
				_ => throw new CultureNotFoundException(nameof(name), "No such culture."),
			};
		}

		var culture = LanguageCulture.FormattingCultureOf(AppLanguage.Parse(code).Value, Resolve);

		culture.Name.Should().Be(nearby);
	}

	/// <summary>
	/// Verifies that a system that knows no culture at all gives the invariant culture for both uses instead of failing.
	/// </summary>
	[Fact]
	public void CultureOf_SystemKnowsNothing_ShouldUseTheInvariantCulture()
	{
		static CultureInfo Resolve(string name) => throw new CultureNotFoundException(name, "No such culture.");

		LanguageCulture.FormattingCultureOf(AppLanguage.Dutch, Resolve).Should().Be(CultureInfo.InvariantCulture);
		LanguageCulture.InterfaceCultureOf(AppLanguage.Dutch, Resolve).Should().Be(CultureInfo.InvariantCulture);
	}
	#endregion
}
