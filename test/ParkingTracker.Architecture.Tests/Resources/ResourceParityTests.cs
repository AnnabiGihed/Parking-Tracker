namespace ParkingTracker.Architecture.Tests.Resources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Guards the three languages (ADR-0044): every neutral <c>.resx</c> under <c>src</c> has a French and a Dutch file with the same keys, non-empty values and the same placeholders; and the comparison itself reports each kind of difference.
/// </summary>
public sealed class ResourceParityTests
{
	#region Static Instances
	/// <summary>
	/// The cultures that need a file next to each neutral file.
	/// </summary>
	private static readonly string[] Cultures = ["fr", "nl"];
	#endregion

	#region Repository Tests
	/// <summary>
	/// Verifies that every neutral resource file has a French and a Dutch file that are in step with it.
	/// </summary>
	[Fact]
	public void EveryNeutralResource_ShouldHaveFrenchAndDutchFilesInStep()
	{
		var problems = new List<string>();
		var neutralFiles = FindNeutralFiles();

		foreach (var neutralPath in neutralFiles)
		{
			foreach (var culture in Cultures)
			{
				var translatedPath = Path.ChangeExtension(neutralPath, $"{culture}.resx");
				if (!File.Exists(translatedPath))
				{
					problems.Add($"{Path.GetFileName(translatedPath)}: file missing");
					continue;
				}

				var differences = ResourceParity.Compare(File.ReadAllText(neutralPath), File.ReadAllText(translatedPath));
				problems.AddRange(differences.Select(difference => $"{Path.GetFileName(translatedPath)}: {difference}"));
			}
		}

		neutralFiles.Should().NotBeEmpty();
		problems.Should().BeEmpty();
	}
	#endregion

	#region Comparison Tests
	/// <summary>
	/// Verifies that files with the same keys, values and placeholders report no difference.
	/// </summary>
	[Fact]
	public void Compare_FilesInStep_ShouldReportNothing()
	{
		var neutral = Resx(("Greeting", "Hello {0}, it is {1:HH:mm}"));
		var translated = Resx(("Greeting", "Bonjour {0}, il est {1:HH:mm}"));

		ResourceParity.Compare(neutral, translated).Should().BeEmpty();
	}

	/// <summary>
	/// Verifies that a key missing from the translated file is reported.
	/// </summary>
	[Fact]
	public void Compare_MissingKey_ShouldBeReported()
	{
		var neutral = Resx(("A", "a"), ("B", "b"));
		var translated = Resx(("A", "x"));

		ResourceParity.Compare(neutral, translated).Should().Equal("B: missing");
	}

	/// <summary>
	/// Verifies that an empty or blank translation is reported.
	/// </summary>
	[Fact]
	public void Compare_EmptyValue_ShouldBeReported()
	{
		var neutral = Resx(("A", "a"), ("B", "b"));
		var translated = Resx(("A", ""), ("B", "  "));

		ResourceParity.Compare(neutral, translated).Should().Equal("A: empty", "B: empty");
	}

	/// <summary>
	/// Verifies that a key only the translated file has is reported.
	/// </summary>
	[Fact]
	public void Compare_ExtraKey_ShouldBeReported()
	{
		var neutral = Resx(("A", "a"));
		var translated = Resx(("A", "x"), ("Z", "z"));

		ResourceParity.Compare(neutral, translated).Should().Equal("Z: not in the neutral file");
	}

	/// <summary>
	/// Verifies that a lost, added or renumbered placeholder is reported.
	/// </summary>
	/// <param name="translation">The translated text.</param>
	[Theory]
	[InlineData("Bonjour")]
	[InlineData("Bonjour {0} {1}")]
	[InlineData("Bonjour {1}")]
	public void Compare_PlaceholdersDiffer_ShouldBeReported(string translation)
	{
		var neutral = Resx(("A", "Hello {0}"));
		var translated = Resx(("A", translation));

		ResourceParity.Compare(neutral, translated).Should().Equal("A: placeholders differ");
	}

	/// <summary>
	/// Verifies that an entry with a type, such as a file or an image, is not read as a text.
	/// </summary>
	[Fact]
	public void ReadEntries_TypedEntry_ShouldBeLeftOut()
	{
		const string resx = "<root><data name=\"Icon\" type=\"System.Resources.ResXFileRef\"><value>a.png</value></data><data name=\"A\"><value>a</value></data></root>";

		ResourceParity.ReadEntries(resx).Keys.Should().Equal("A");
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Finds the neutral resource files under <c>src</c>: those whose name has no culture suffix.
	/// </summary>
	/// <returns>The full paths of the neutral files.</returns>
	private static List<string> FindNeutralFiles()
	{
		var source = Path.Combine(RepositoryRoot.Find(), "src");
		return Directory.EnumerateFiles(source, "*.resx", SearchOption.AllDirectories)
			.Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
			.Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
			.Where(path => Cultures.All(culture => !Path.GetFileNameWithoutExtension(path).EndsWith($".{culture}", StringComparison.Ordinal)))
			.ToList();
	}

	/// <summary>
	/// Builds the XML of a resource file with the given entries.
	/// </summary>
	/// <param name="entries">The key and value of each entry.</param>
	/// <returns>The XML text.</returns>
	private static string Resx(params (string Key, string Value)[] entries)
	{
		var data = string.Concat(entries.Select(entry => $"<data name=\"{entry.Key}\" xml:space=\"preserve\"><value>{entry.Value}</value></data>"));
		return $"<root>{data}</root>";
	}
	#endregion
}
