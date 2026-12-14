using ParkingTracker.Architecture.Tests.Scanning;
using Xunit.Abstractions;

namespace ParkingTracker.Architecture.Tests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Fails when a user text is written in the code of any file under <c>src</c> (ADR-0044, section 7), and prints how many <c>not-user-text</c> markers the scanned files carry so a review sees them grow.
/// </summary>
/// <param name="output">The test output.</param>
public sealed class SourceTextScanTests(ITestOutputHelper output)
{
	#region Static Instances
	/// <summary>
	/// The folders to scan, relative to the repository root: the whole of the source.
	/// </summary>
	private static readonly string[] SourceFolders = ["src"];
	#endregion

	#region Repository Tests
	/// <summary>
	/// Verifies that no file under <c>src</c> holds a user text written in code.
	/// </summary>
	[Fact]
	public void Source_ShouldHoldNoUserTextInCode()
	{
		var report = SourceTextScanner.Scan(RepositoryRoot.Find(), SourceFolders);

		output.WriteLine($"not-user-text markers: {report.MarkerCount}");
		report.Findings.Select(finding => finding.ToString()).Should().BeEmpty();
	}
	#endregion
}
