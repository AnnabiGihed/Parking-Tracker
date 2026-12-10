namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="ScriptTextScanner"/> on small sample sources: quoted texts of two or more words are flagged; comments, identifiers, paths and marked lines are skipped.
/// </summary>
public sealed class ScriptTextScannerTests
{
	#region Flagged Tests
	/// <summary>
	/// Verifies that a quoted text of two or more words is flagged, for each kind of quote, with its line.
	/// </summary>
	/// <param name="quote">The quote character.</param>
	[Theory]
	[InlineData("'")]
	[InlineData("\"")]
	[InlineData("`")]
	public void Scan_QuotedWords_ShouldBeFlagged(string quote)
	{
		var source = $"const a = 1;\nlabel.textContent = {quote}Your car{quote};";

		var findings = ScriptTextScanner.Scan(source, "map.js");

		findings.Should().ContainSingle().Which.Should().BeEquivalentTo(new UserTextFinding("map.js", 2, "Your car", "two-words"));
	}

	/// <summary>
	/// Verifies that the line number stays true after a block comment and a multi-line template.
	/// </summary>
	[Fact]
	public void Scan_AfterBlockCommentAndTemplate_ShouldKeepLineNumbers()
	{
		const string source = "/* one\ntwo */\nconst t = `a\nb`;\nconst x = 'Hello world';";

		ScriptTextScanner.Scan(source, "map.js").Should().ContainSingle().Which.Line.Should().Be(5);
	}
	#endregion

	#region Exempt Tests
	/// <summary>
	/// Verifies that comments, single words, selectors, paths, URLs and escaped quotes are skipped.
	/// </summary>
	/// <param name="source">The sample source.</param>
	[Theory]
	[InlineData("// Show the car here\nconst a = 1;")]
	[InlineData("/* Show the car here */ const a = 1;")]
	[InlineData("const a = 'car';")]
	[InlineData("const a = 'leaflet-container';")]
	[InlineData("const a = '/js/map.js and more';")]
	[InlineData("const a = 'https://tile.example.org/a b';")]
	[InlineData("const a = 'don\\'t';")]
	[InlineData("const a = '';")]
	public void Scan_ExemptSample_ShouldBeSkipped(string source)
	{
		ScriptTextScanner.Scan(source, "map.js").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a marker comment with a reason skips the text on its line.
	/// </summary>
	[Fact]
	public void Scan_MarkerWithReason_ShouldSkipThatLine()
	{
		const string source = "log('two words'); // not-user-text: a console diagnostic\nlog('other words');";

		ScriptTextScanner.Scan(source, "map.js").Should().ContainSingle().Which.Line.Should().Be(2);
	}
	#endregion
}
