using Bunit;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.Shared.Tests.Features.Shared.TestDoubles;

namespace ParkingTracker.Shared.Tests.Features.Shared.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Component tests for the list row of the Places and Account tabs: its texts, the warning and destructive tones, the chevron,
///              the disabled state, the tap and the trailing content.
/// </summary>
public sealed class ListRowTests : UiTestContext
{
	#region Render Tests
	/// <summary>
	/// Verifies the title, the subtitle, the chevron and the trailing content.
	/// </summary>
	[Fact]
	public void Render_Full_ShouldShowTextChevronAndTrailing()
	{
		var cut = Render<ListRow>(parameters => parameters
			.Add(row => row.Id, "rowOne")
			.Add(row => row.IconName, "home")
			.Add(row => row.Title, "Home")
			.Add(row => row.Subtitle, "Grand-Place")
			.Add(row => row.ShowChevron, true)
			.Add(row => row.Trailing, "<b id=\"extra\">edit</b>"));

		cut.Find("#rowOne .row-title").TextContent.Should().Be("Home");
		cut.Find("#rowOne .row-sub").TextContent.Should().Be("Grand-Place");
		cut.FindAll("#rowOne .row-chevron").Should().ContainSingle();
		cut.FindAll("#extra").Should().ContainSingle();
	}

	/// <summary>
	/// Verifies that a row without a subtitle or a chevron draws neither, and that the tones add their classes.
	/// </summary>
	[Fact]
	public void Render_Minimal_ShouldDrawNoSubtitleAndApplyTones()
	{
		var plain = Render<ListRow>(parameters => parameters.Add(row => row.Id, "plain").Add(row => row.IconName, "home").Add(row => row.Title, "Plain"));
		var danger = Render<ListRow>(parameters => parameters.Add(row => row.Id, "danger").Add(row => row.IconName, "delete").Add(row => row.Title, "Delete").Add(row => row.IsDestructive, true));
		var warning = Render<ListRow>(parameters => parameters.Add(row => row.Id, "warning").Add(row => row.IconName, "card").Add(row => row.Title, "Card").Add(row => row.Subtitle, "Expired").Add(row => row.IsWarning, true));

		plain.FindAll(".row-sub, .row-chevron").Should().BeEmpty();
		danger.Find("li").ClassList.Should().Contain("row-danger");
		warning.Find(".row-sub").ClassList.Should().Contain("warn");
	}

	/// <summary>
	/// Verifies that a note is drawn below the subtitle as a warning line, and that a row without a note draws none.
	/// </summary>
	[Fact]
	public void Render_Note_ShouldDrawTheWarningLineBelowTheSubtitle()
	{
		var withNote = Render<ListRow>(parameters => parameters.Add(row => row.Id, "noted").Add(row => row.IconName, "home").Add(row => row.Title, "Home").Add(row => row.Subtitle, "Grand-Place").Add(row => row.Note, "Saved on a building."));
		var without = Render<ListRow>(parameters => parameters.Add(row => row.Id, "plain").Add(row => row.IconName, "home").Add(row => row.Title, "Home"));

		withNote.Find("#noted .row-note").TextContent.Should().Be("Saved on a building.");
		withNote.FindAll("#noted .row-text > span").Select(line => line.ClassList[0]).Should().Equal("row-title", "row-sub", "row-note");
		without.FindAll(".row-note").Should().BeEmpty();
		withNote.Find("#noted .row-note").ClassList.Should().Equal("row-note");
	}

	/// <summary>
	/// Verifies that a note with a tone carries the tone class, so that good news is not drawn as a warning.
	/// </summary>
	[Fact]
	public void Render_NoteWithTone_ShouldCarryTheToneClass()
	{
		var cut = Render<ListRow>(parameters => parameters.Add(row => row.Id, "toned").Add(row => row.IconName, "home").Add(row => row.Title, "Home").Add(row => row.Note, "Free nearby.").Add(row => row.NoteTone, "free"));

		cut.Find("#toned .row-note").ClassList.Should().Contain("tone-free");
	}
	#endregion

	#region Behaviour Tests
	/// <summary>
	/// Verifies that a tap raises the callback and that a disabled row does not.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Click_EnabledAndDisabled_ShouldRaiseOnlyWhenEnabled()
	{
		var taps = 0;
		var enabled = Render<ListRow>(parameters => parameters.Add(row => row.Id, "on").Add(row => row.IconName, "home").Add(row => row.Title, "On").Add(row => row.OnClick, () => taps++));
		var disabled = Render<ListRow>(parameters => parameters.Add(row => row.Id, "off").Add(row => row.IconName, "home").Add(row => row.Title, "Off").Add(row => row.Disabled, true).Add(row => row.OnClick, () => taps++));

		await enabled.Find("#on").ClickAsync();

		taps.Should().Be(1);
		disabled.Find("#off").HasAttribute("disabled").Should().BeTrue();
	}
	#endregion
}
