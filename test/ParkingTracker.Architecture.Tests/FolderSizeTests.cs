using Xunit.Abstractions;

namespace ParkingTracker.Architecture.Tests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Fails when a folder under <c>src</c> or <c>test</c> holds more than 15 files (owner rule R12), so a folder that grows past the limit is split by concept in the change that grows it.
/// </summary>
/// <param name="output">The test output.</param>
public sealed class FolderSizeTests(ITestOutputHelper output)
{
	#region Constants
	/// <summary>
	/// The most files a folder may hold directly (owner rule R12, T2 in the owner rules work plan). Past it, the folder is
	/// split into subfolders named after the concept, never by raising this limit.
	/// </summary>
	private const int MaxFilesPerFolder = 15;
	#endregion

	#region Static Instances
	/// <summary>
	/// The folders to measure, relative to the repository root.
	/// </summary>
	private static readonly string[] MeasuredFolders = ["src", "test"];

	/// <summary>
	/// The folder names that are not measured: generated migrations, resource folders (one <c>.resx</c> per language and
	/// area), build output, and restored or vendored libraries.
	/// </summary>
	private static readonly HashSet<string> ExemptFolderNames = new(StringComparer.OrdinalIgnoreCase)
	{
		"Migrations", "Resources", "bin", "obj", "node_modules", "TestResults", ".vs", "lib",
	};
	#endregion

	#region Repository Tests
	/// <summary>
	/// Verifies that no folder under <c>src</c> or <c>test</c> holds more files than the limit.
	/// </summary>
	[Fact]
	public void Folders_ShouldHoldNoMoreFilesThanTheLimit()
	{
		var root = RepositoryRoot.Find();

		var offenders = MeasuredFolders
			.Select(folder => Path.Combine(root, folder))
			.Where(Directory.Exists)
			.SelectMany(FindOversizedFolders)
			.OrderByDescending(offender => offender.FileCount)
			.ThenBy(offender => offender.Folder, StringComparer.Ordinal)
			.Select(offender => $"{Path.GetRelativePath(root, offender.Folder).Replace('\\', '/')} holds {offender.FileCount} files; the limit is {MaxFilesPerFolder} (owner rule R12), split it by concept into subfolders")
			.ToList();

		output.WriteLine($"folders over the limit: {offenders.Count}");
		offenders.Should().BeEmpty();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Walks a folder tree and lists the folders that hold more files than the limit, skipping the exempt folders.
	/// </summary>
	/// <param name="folder">The folder to start at.</param>
	/// <returns>Every oversized folder under <paramref name="folder"/>, itself included, with its file count.</returns>
	private static IEnumerable<(string Folder, int FileCount)> FindOversizedFolders(string folder)
	{
		var fileCount = Directory.EnumerateFiles(folder).Count();
		if (fileCount > MaxFilesPerFolder)
		{
			yield return (folder, fileCount);
		}

		var children = Directory.EnumerateDirectories(folder)
			.Where(child => !ExemptFolderNames.Contains(Path.GetFileName(child)));
		foreach (var oversized in children.SelectMany(FindOversizedFolders))
		{
			yield return oversized;
		}
	}
	#endregion
}
