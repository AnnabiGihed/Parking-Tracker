using System.Globalization;
using System.Resources;
using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.ViewModels.Tests.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for the feature texts of the phone (ADR-0044, step 6): a representative text of each text file reads in French
///              and Dutch with its arguments filled, and <see cref="ResourceText"/> fills the placeholders of a template. The texts are read
///              for an explicit culture, so that no test changes the culture of the thread.
/// </summary>
public sealed class FeatureTextsTranslationTests
{
	#region Translation Tests
	/// <summary>
	/// Verifies that a text of the spot check, with an argument, is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData("fr", "Heures payantes : 09:00-19:00")]
	[InlineData("nl", "Betaaltijden: 09:00-19:00")]
	public void SpotCheckTexts_UntilPaidHours_ShouldBeWrittenInTheLanguage(string language, string expected)
	{
		Render(SpotCheckTexts.ResourceManager, nameof(SpotCheckTexts.UntilPaidHours), language, "09:00-19:00").Should().Be(expected);
	}

	/// <summary>
	/// Verifies that a text of the Car tab, with an argument, is written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="expected">The expected text.</param>
	[Theory]
	[InlineData("fr", "Voiture, 28 minutes restantes")]
	[InlineData("nl", "Auto, nog 28 minutes")]
	public void CarTabTexts_TabCarLeft_ShouldBeWrittenInTheLanguage(string language, string expected)
	{
		Render(CarTabTexts.ResourceManager, nameof(CarTabTexts.TabCarLeft), language, "28 minutes").Should().Be(expected);
	}

	/// <summary>
	/// Verifies that the title of the Places tab and a text of its picker are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="title">The expected title of the tab.</param>
	/// <param name="refusal">The expected refusal of a place outside Brussels, for a home.</param>
	[Theory]
	[InlineData("fr", "Vos lieux", "Domicile doit se trouver dans la Région de Bruxelles-Capitale.")]
	[InlineData("nl", "Je plaatsen", "Thuis moet in het Brussels Hoofdstedelijk Gewest liggen.")]
	public void PlacesTexts_TitleAndRefusal_ShouldBeWrittenInTheLanguage(string language, string title, string refusal)
	{
		Render(PlacesTexts.ResourceManager, nameof(PlacesTexts.YourPlaces), language).Should().Be(title);
		var home = Render(PlacesTexts.ResourceManager, nameof(PlacesTexts.PlaceNameHome), language);
		Render(PlacesTexts.ResourceManager, nameof(PlacesTexts.OutsideBrussels), language, home).Should().Be(refusal);
	}

	/// <summary>
	/// Verifies that the legend and the status line of the map layers are written in French and Dutch.
	/// </summary>
	/// <param name="language">The language code.</param>
	/// <param name="legend">The expected legend label of the red zone.</param>
	/// <param name="status">The expected status line.</param>
	[Theory]
	[InlineData("fr", "Zone rouge", "Où votre carte fonctionne + places de stationnement · mis à jour 14:05")]
	[InlineData("nl", "Rode zone", "Waar je kaart werkt + parkeerplaatsen · bijgewerkt 14:05")]
	public void MapTexts_LegendAndStatus_ShouldBeWrittenInTheLanguage(string language, string legend, string status)
	{
		Render(MapTexts.ResourceManager, nameof(MapTexts.LegendRedZone), language).Should().Be(legend);
		Render(MapTexts.ResourceManager, nameof(MapTexts.StatusCardWorksSpaces), language, "14:05").Should().Be(status);
	}
	#endregion

	#region Format Tests
	/// <summary>
	/// Verifies that <see cref="ResourceText.Format"/> fills the numbered placeholders of a template.
	/// </summary>
	[Fact]
	public void Format_Template_ShouldFillThePlaceholders()
	{
		ResourceText.Format("{1} before {0}", "b", "a").Should().Be("a before b");
	}

	/// <summary>
	/// Verifies that a template that is not a valid composite format is refused.
	/// </summary>
	[Fact]
	public void Format_InvalidTemplate_ShouldThrowFormatException()
	{
		var act = () => ResourceText.Format("{0", "a");

		act.Should().Throw<FormatException>();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads a text of a file for a language and fills its placeholders.
	/// </summary>
	/// <param name="manager">The resource manager of the file.</param>
	/// <param name="key">The key of the text.</param>
	/// <param name="language">The language code.</param>
	/// <param name="arguments">The values for the placeholders.</param>
	/// <returns>The text.</returns>
	private static string Render(ResourceManager manager, string key, string language, params object[] arguments)
	{
		var culture = CultureInfo.GetCultureInfo(language);
		var template = manager.GetString(key, culture);
		template.Should().NotBeNull($"'{key}' must have a text in '{language}'");
		return string.Format(culture, template, arguments);
	}
	#endregion
}
