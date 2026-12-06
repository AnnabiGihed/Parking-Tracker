using ParkingTracker.ViewModels.Features.Shared.Settings;

namespace ParkingTracker.ViewModels.Tests.Features.Shared.Settings;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="LegacyHtmlText"/>: tags are removed, entities are decoded and white space is collapsed.
/// </summary>
public sealed class LegacyHtmlTextTests
{
	#region ToPlainText Tests
	/// <summary>
	/// Verifies that markup, entities and white space are turned into plain text.
	/// </summary>
	/// <param name="saved">The saved text.</param>
	/// <param name="expected">The plain text.</param>
	[Theory]
	[InlineData("<b>Avenue louise 218</b>", "Avenue louise 218")]
	[InlineData("<b>Rue de l&#39;Etuve &amp; Co</b>", "Rue de l'Etuve & Co")]
	[InlineData("  Avenue\n\t Louise   <br/> 216  ", "Avenue Louise 216")]
	[InlineData("Avenue<br>Louise", "Avenue Louise")]
	[InlineData("a < b", "a < b")]
	[InlineData("Plain text", "Plain text")]
	[InlineData("<div><b>Rue</b> <i>Neuve</i></div>", "Rue Neuve")]
	[InlineData("<b>Rue Neuve", "Rue Neuve")]
	[InlineData("Rue <b", "Rue <b")]
	public void ToPlainText_Markup_ShouldGivePlainText(string saved, string expected)
	{
		LegacyHtmlText.ToPlainText(saved).Should().Be(expected);
	}

	/// <summary>
	/// Verifies that nothing, or only markup, gives an empty text.
	/// </summary>
	/// <param name="saved">The saved text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("<b></b>")]
	public void ToPlainText_NoText_ShouldGiveEmpty(string? saved)
	{
		LegacyHtmlText.ToPlainText(saved).Should().BeEmpty();
	}
	#endregion
}
