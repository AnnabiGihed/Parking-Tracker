namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Scans the folders of the repository that have moved their user texts to resources: C# and Razor files, and our own scripts under <c>wwwroot/js</c>. Generated code, migrations, seeding code, test projects and vendored libraries are left out.
/// </summary>
public static class SourceTextScanner
{
	#region Static Instances
	/// <summary>
	/// The folder names that are never scanned.
	/// </summary>
	private static readonly string[] ExcludedFolders = ["obj", "bin", "Migrations", "node_modules", "lib", "vendor"];

	/// <summary>
	/// The endings of generated file names.
	/// </summary>
	private static readonly string[] GeneratedSuffixes = [".Designer.cs", ".g.cs", ".g.i.cs", ".min.js"];
	#endregion

	#region Public Methods
	/// <summary>
	/// Scans every file of the folders that applies to a scanner.
	/// </summary>
	/// <param name="repositoryRoot">The root of the repository.</param>
	/// <param name="folders">The folders to scan, relative to the root (the list of folders already moved to resources).</param>
	/// <returns>The findings and the number of marker comments met.</returns>
	public static ScanReport Scan(string repositoryRoot, IEnumerable<string> folders)
	{
		var findings = new List<UserTextFinding>();
		var markers = 0;

		foreach (var file in folders.SelectMany(folder => ListFiles(repositoryRoot, folder)))
		{
			var source = File.ReadAllText(file);
			var relativePath = Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/');
			markers += TextHeuristics.CountMarkers(source);
			findings.AddRange(ScanFile(source, relativePath));
		}

		return new ScanReport(findings, markers);
	}

	/// <summary>
	/// Tells whether a file is left out of the scan: generated, migration, seeding code, a test project or a vendored library.
	/// </summary>
	/// <param name="relativePath">The path of the file with forward slashes.</param>
	/// <returns><see langword="true"/> when the file is not scanned.</returns>
	public static bool IsExcluded(string relativePath)
	{
		var segments = relativePath.Split('/');
		var fileName = segments[^1];
		var folders = segments[..^1];

		return folders.Any(folder => ExcludedFolders.Contains(folder, StringComparer.OrdinalIgnoreCase) || folder.EndsWith(".Tests", StringComparison.Ordinal))
			|| GeneratedSuffixes.Any(suffix => fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
			|| segments.Any(segment => segment.Contains("Seed", StringComparison.OrdinalIgnoreCase))
			|| fileName.Contains("leaflet", StringComparison.OrdinalIgnoreCase);
	}
	#endregion

	#region Private Methods
	/// <summary>
	/// Lists the files of a folder that a scanner applies to and that are not excluded.
	/// </summary>
	/// <param name="repositoryRoot">The root of the repository.</param>
	/// <param name="folder">The folder, relative to the root.</param>
	/// <returns>The full paths of the files.</returns>
	private static IEnumerable<string> ListFiles(string repositoryRoot, string folder)
	{
		var full = Path.Combine(repositoryRoot, folder);
		return Directory.EnumerateFiles(full, "*.*", SearchOption.AllDirectories)
			.Where(file => IsScannedKind(Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/')))
			.Where(file => !IsExcluded(Path.GetRelativePath(repositoryRoot, file).Replace('\\', '/')));
	}

	/// <summary>
	/// Tells whether the path is a C# file, a Razor file or a script under <c>wwwroot/js</c>.
	/// </summary>
	/// <param name="relativePath">The path with forward slashes.</param>
	/// <returns><see langword="true"/> when a scanner applies.</returns>
	private static bool IsScannedKind(string relativePath)
	{
		return relativePath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
			|| relativePath.EndsWith(".razor", StringComparison.OrdinalIgnoreCase)
			|| (relativePath.EndsWith(".js", StringComparison.OrdinalIgnoreCase) && relativePath.Contains("/wwwroot/js/", StringComparison.OrdinalIgnoreCase));
	}

	/// <summary>
	/// Runs the scanner that matches the file kind.
	/// </summary>
	/// <param name="source">The text of the file.</param>
	/// <param name="relativePath">The path to report.</param>
	/// <returns>The findings of the file.</returns>
	private static IReadOnlyList<UserTextFinding> ScanFile(string source, string relativePath)
	{
		if (relativePath.EndsWith(".razor", StringComparison.OrdinalIgnoreCase))
		{
			return RazorTextScanner.Scan(source, relativePath);
		}

		return relativePath.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
			? ScriptTextScanner.Scan(source, relativePath)
			: CSharpTextScanner.Scan(source, relativePath);
	}
	#endregion
}
