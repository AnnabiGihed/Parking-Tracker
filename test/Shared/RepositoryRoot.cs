using System.Runtime.CompilerServices;

namespace ParkingTracker.TestSupport;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Finds the root of the repository from the folder the tests run in, by looking up for the solution file.
///              The test projects that read files of the repository share this file by link.
/// </summary>
internal static class RepositoryRoot
{
	#region Public Methods
	/// <summary>
	/// Finds the folder that holds <c>ParkingTracker.slnx</c>, starting at the test output folder and going up. When the
	/// output sits outside the repository (<c>dotnet test --artifacts-path</c> elsewhere), it starts at the folder this
	/// source file was compiled from instead.
	/// </summary>
	/// <param name="sourceFile">Filled in by the compiler with the path of this file; callers leave it out.</param>
	/// <returns>The full path of the repository root.</returns>
	/// <exception cref="DirectoryNotFoundException">No parent folder of either start holds the solution file.</exception>
	public static string Find([CallerFilePath] string sourceFile = "")
	{
		return FindAbove(AppContext.BaseDirectory)
			?? FindAbove(Path.GetDirectoryName(sourceFile))
			?? throw new DirectoryNotFoundException("The folder with ParkingTracker.slnx is not above the test output or the test sources.");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Looks up from a folder for the one that holds the solution file.
	/// </summary>
	/// <param name="start">The folder to start at, or <see langword="null"/> when there is none.</param>
	/// <returns>The full path of the repository root, or <see langword="null"/> when no parent folder holds the solution.</returns>
	private static string? FindAbove(string? start)
	{
		var directory = string.IsNullOrEmpty(start) ? null : new DirectoryInfo(start);
		while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ParkingTracker.slnx")))
		{
			directory = directory.Parent;
		}

		return directory?.FullName;
	}
	#endregion
}
