namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="CSharpTextScanner"/> on small sample sources: each rule flags its positive sample and each exemption is skipped.
/// </summary>
public sealed class CSharpTextScannerTests
{
	#region Flagged Tests
	/// <summary>
	/// Verifies that a literal of two or more words is flagged, with its line.
	/// </summary>
	[Fact]
	public void Scan_TwoWordLiteral_ShouldBeFlagged()
	{
		const string source = "class A\n{\n\tstring M() => Format(\"You drove away\");\n}";

		var findings = CSharpTextScanner.Scan(source, "A.cs");

		findings.Should().ContainSingle().Which.Should().BeEquivalentTo(new UserTextFinding("A.cs", 3, "You drove away", "two-words"));
	}

	/// <summary>
	/// Verifies that the literal part of an interpolated string is flagged.
	/// </summary>
	[Fact]
	public void Scan_InterpolatedStringWithWords_ShouldBeFlagged()
	{
		const string source = "class A { string M(int n) => Format($\"Free on {n} streets\"); }";

		CSharpTextScanner.Scan(source, "A.cs").Should().ContainSingle().Which.Text.Should().Be("Free on ");
	}

	/// <summary>
	/// Verifies that a single word given to a member named like a text is flagged, by assignment, named argument, initializer and expression body.
	/// </summary>
	/// <param name="source">The sample source.</param>
	[Theory]
	[InlineData("class A { void M(B b) { b.Title = \"Save\"; } }")]
	[InlineData("class A { void M() { Show(label: \"Save\"); } }")]
	[InlineData("class A { string ButtonText = \"Save\"; }")]
	[InlineData("class A { string Header => \"Save\"; }")]
	[InlineData("class A { void M() { var b = new B { Placeholder = \"Name\" }; } }")]
	[InlineData("class A { void M(bool x, string other) { var Body = x ? \"Yes\" : other; } }")]
	public void Scan_SingleWordToTextMember_ShouldBeFlagged(string source)
	{
		CSharpTextScanner.Scan(source, "A.cs").Should().ContainSingle().Which.Rule.Should().Be("text-member");
	}
	#endregion

	#region Exempt Tests
	/// <summary>
	/// Verifies that texts that never reach a user, or are not words, are skipped.
	/// </summary>
	/// <param name="source">The sample source.</param>
	[Theory]
	[InlineData("class A { string Name = \"Save\"; }")]
	[InlineData("class A { string M() => \"Id\"; }")]
	[InlineData("[Route(\"api v1 cars\")] class A { }")]
	[InlineData("class A { void M(ILogger l) { l.LogInformation(\"The car was saved\"); } }")]
	[InlineData("class A { void M() { throw new InvalidOperationException(\"The car was not saved\"); } }")]
	[InlineData("class A { static readonly Error X = new(\"Car.Missing\", \"There is no car here\"); }")]
	[InlineData("class A { Error M() => new Error(\"Car.Missing\", \"There is no car here\"); }")]
	[InlineData("class A { string Url = \"https://example.org/a path here\"; }")]
	[InlineData("class A { string Path = \"/api/v1 me preferences\"; }")]
	[InlineData("class A { string Format = \"{0} meters away\"; }")]
	[InlineData("class A { string Mime = \"application/json\"; }")]
	[InlineData("class A { string Title = \"application/json\"; }")]
	[InlineData("class A { string Name = nameof(A); }")]
	[InlineData("class A { void M() { Show(context: \"Save\"); } }")]
	[InlineData("class A { string Empty = \"\"; string Space = \" \"; string Digits = \"12 34\"; }")]
	public void Scan_ExemptSample_ShouldBeSkipped(string source)
	{
		CSharpTextScanner.Scan(source, "A.cs").Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a marker comment with a reason skips the text on its line, and one without a reason does not.
	/// </summary>
	[Fact]
	public void Scan_MarkerWithReason_ShouldSkipOnlyThatLine()
	{
		const string source = "class A\n{\n\tstring A1 = \"two words\"; // not-user-text: a log key\n\tstring A2 = \"two words\"; // not-user-text:\n}";

		CSharpTextScanner.Scan(source, "A.cs").Should().ContainSingle().Which.Line.Should().Be(4);
	}

	/// <summary>
	/// Verifies that a marker on the line above a raw string literal skips it, and that the line above a plain literal does not.
	/// </summary>
	[Fact]
	public void Scan_MarkerAboveRawString_ShouldSkipOnlyTheRawString()
	{
		const string source = "class A\n{\n\tstring A1 = // not-user-text: a SQL statement\n\t\t\"\"\"\n\t\tSELECT one FROM two\n\t\t\"\"\";\n\tstring A2 = // not-user-text: a SQL statement\n\t\t\"two words\";\n}";

		CSharpTextScanner.Scan(source, "A.cs").Should().ContainSingle().Which.Line.Should().Be(8);
	}
	#endregion
}
