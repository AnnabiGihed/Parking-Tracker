namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests for <see cref="SourceTextScanner"/>: which files are left out, which folders are read, and the marker count.
/// </summary>
public sealed class SourceTextScannerTests : IDisposable
{
	#region Fields
	/// <summary>
	/// A temporary repository root for the folder tests.
	/// </summary>
	private readonly string root = Directory.CreateTempSubdirectory("scanner-tests").FullName;
	#endregion

	#region Exclusion Tests
	/// <summary>
	/// Verifies that generated, migration, seeding, test, build-output and vendored files are excluded.
	/// </summary>
	/// <param name="path">The relative path.</param>
	[Theory]
	[InlineData("src/A/obj/Debug/A.g.cs")]
	[InlineData("src/A/Resources/CarTexts.Designer.cs")]
	[InlineData("src/A/Migrations/20260101_Init.cs")]
	[InlineData("src/A/Seeding/SeedData.cs")]
	[InlineData("src/A/Seed.cs")]
	[InlineData("src/A.Tests/Thing.cs")]
	[InlineData("src/A/wwwroot/lib/leaflet/leaflet.js")]
	[InlineData("src/A/wwwroot/js/leaflet-src.js")]
	[InlineData("src/A/wwwroot/js/app.min.js")]
	public void IsExcluded_ExcludedPath_ShouldBeTrue(string path)
	{
		SourceTextScanner.IsExcluded(path).Should().BeTrue();
	}

	/// <summary>
	/// Verifies that an ordinary source file is not excluded.
	/// </summary>
	[Fact]
	public void IsExcluded_OrdinaryFile_ShouldBeFalse()
	{
		SourceTextScanner.IsExcluded("src/A/Features/Thing.cs").Should().BeFalse();
	}
	#endregion

	#region Scan Tests
	/// <summary>
	/// Verifies that no folder scans nothing.
	/// </summary>
	[Fact]
	public void Scan_NoFolders_ShouldFindNothing()
	{
		var report = SourceTextScanner.Scan(root, []);

		report.Findings.Should().BeEmpty();
		report.MarkerCount.Should().Be(0);
	}

	/// <summary>
	/// Verifies that C#, Razor and own script files of a listed folder are scanned, that other kinds and excluded files are not, and that markers are counted.
	/// </summary>
	[Fact]
	public void Scan_ListedFolder_ShouldScanEachKindAndCountMarkers()
	{
		Write("src/A/Thing.cs", "class A { string M() => Format(\"two words\"); string N() => Format(\"more words\"); // not-user-text: sample\n}");
		Write("src/A/Page.razor", "<p>Save</p>");
		Write("src/A/wwwroot/js/map.js", "const a = 'two words';");
		Write("src/A/wwwroot/other/notes.js", "const a = 'two words';");
		Write("src/A/readme.txt", "two words");
		Write("src/A/obj/Gen.cs", "class G { string M() => \"two words\"; }");
		Write("src/B/Other.cs", "class B { string M() => \"two words\"; }");

		var report = SourceTextScanner.Scan(root, ["src/A"]);

		report.Findings.Select(finding => finding.File).Should().BeEquivalentTo("src/A/Page.razor", "src/A/wwwroot/js/map.js");
		report.MarkerCount.Should().Be(1);
	}
	#endregion

	#region IDisposable Members
	/// <inheritdoc />
	public void Dispose()
	{
		Directory.Delete(root, recursive: true);
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Writes a file under the temporary root, creating its folders.
	/// </summary>
	/// <param name="relativePath">The path under the root.</param>
	/// <param name="content">The file content.</param>
	private void Write(string relativePath, string content)
	{
		var full = Path.Combine(root, relativePath);
		Directory.CreateDirectory(Path.GetDirectoryName(full)!);
		File.WriteAllText(full, content);
	}
	#endregion
}
