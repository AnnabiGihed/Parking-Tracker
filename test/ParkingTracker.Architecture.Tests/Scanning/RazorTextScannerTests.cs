namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="RazorTextScanner"/> on small sample sources: text between tags and user-visible attributes are flagged; code, comments, expressions, directives and entities are skipped.
/// </summary>
public sealed class RazorTextScannerTests
{
	#region Flagged Tests
	/// <summary>
	/// Verifies that a word between tags is flagged, with its line.
	/// </summary>
	[Fact]
	public void Scan_TextBetweenTags_ShouldBeFlagged()
	{
		const string source = "<div>\n\t<p>Save</p>\n</div>";

		var findings = RazorTextScanner.Scan(source, "A.razor");

		findings.Should().ContainSingle().Which.Should().BeEquivalentTo(new UserTextFinding("A.razor", 2, "Save", "markup-text"));
	}

	/// <summary>
	/// Verifies that text beside an expression is flagged, and that text inside a control construct is too.
	/// </summary>
	[Fact]
	public void Scan_TextBesideExpressionAndInsideIf_ShouldBeFlagged()
	{
		const string source = "<p>Total: @Model.Count</p>\n@if (Model.Any())\n{\n\t<p>Nothing</p>\n}\nelse\n{\n}";

		RazorTextScanner.Scan(source, "A.razor").Select(finding => finding.Text).Should().Equal("Total:", "Nothing");
	}

	/// <summary>
	/// Verifies that a user-visible attribute with a letter is flagged, on the line of the attribute.
	/// </summary>
	/// <param name="source">The sample source.</param>
	[Theory]
	[InlineData("<button title=\"Close\"></button>")]
	[InlineData("<input placeholder=\"Name\" />")]
	[InlineData("<img alt=\"A car\" />")]
	[InlineData("<button aria-label=\"Close\"></button>")]
	[InlineData("<RadzenButton Text=\"Save\" />")]
	[InlineData("<RadzenDropDown Placeholder=\"Pick\" EmptyText=\"None\" />")]
	[InlineData("<RadzenCard Title=\"Car: @Name\" />")]
	public void Scan_VisibleAttributeWithLetter_ShouldBeFlagged(string source)
	{
		RazorTextScanner.Scan(source, "A.razor").Should().NotBeEmpty().And.OnlyContain(finding => finding.Rule == "visible-attribute");
	}

	/// <summary>
	/// Verifies that the line of an attribute on a later line of a tag is reported.
	/// </summary>
	[Fact]
	public void Scan_AttributeOnLaterLine_ShouldReportItsLine()
	{
		const string source = "<p>@Name</p>\n<RadzenButton\n\tClass=\"a\"\n\tText=\"Save\" />";

		RazorTextScanner.Scan(source, "A.razor").Should().ContainSingle().Which.Line.Should().Be(4);
	}
	#endregion

	#region Exempt Tests
	/// <summary>
	/// Verifies that code, comments, expressions, directives, entities, symbols and script content are skipped.
	/// </summary>
	/// <param name="source">The sample source.</param>
	[Theory]
	[InlineData("@page \"/car\"\n@using System.Linq\n@inject IThing Thing\n<p>@Thing.Name</p>")]
	[InlineData("@* Show the car here *@\n<p>@(Thing.Count > 0 ? \"Some cars\" : \"No cars\")</p>")]
	[InlineData("<!-- Show the car here -->\n<p>&nbsp;&times;</p>")]
	[InlineData("<p>12 / 34 ✓</p>")]
	[InlineData("<button title=\"@Texts.Close\" Text=\"@Texts.Save\" class=\"btn\" @onclick=\"() => Save()\"></button>")]
	[InlineData("<input placeholder=\"@(Texts.Name)\" />")]
	[InlineData("<input title=\"\" placeholder=\"123\" />")]
	[InlineData("<p class=\"Text-muted\" data-title=\"Hello\">@Texts.Hello</p>")]
	[InlineData("<script>var t = 'Hello world';</script><style>.a { color: red; }</style>")]
	[InlineData("<p>@Texts.Hello</p>\n@code\n{\n\tprivate string name = \"Hello world\";\n\tvoid Save() { }\n}")]
	[InlineData("@{\n\tvar title = \"Hello world\";\n}\n<p>@title</p>")]
	[InlineData("@foreach (var car in Cars)\n{\n\t<p>@car.Name</p>\n}")]
	public void Scan_ExemptSample_ShouldBeSkipped(string source)
	{
		RazorTextScanner.Scan(source, "A.razor").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a marker comment with a reason skips the text on its line.
	/// </summary>
	[Fact]
	public void Scan_MarkerWithReason_ShouldSkipThatLine()
	{
		const string source = "<p>Save</p> @* not-user-text: a test fixture *@\n<p>Cancel</p>";

		RazorTextScanner.Scan(source, "A.razor").Should().ContainSingle().Which.Text.Should().Be("Cancel");
	}
	#endregion
}
