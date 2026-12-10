using ParkingTracker.Architecture.Tests.Scanning;
using Xunit.Abstractions;

namespace ParkingTracker.Architecture.Tests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Fails when a user text is written in the code of a folder that has moved its texts to resources (ADR-0044, section 7), and prints how many <c>not-user-text</c> markers the scanned files carry so a review sees them grow.
/// </summary>
/// <param name="output">The test output.</param>
public sealed class SourceTextScanTests(ITestOutputHelper output)
{
	#region Repository Tests
	/// <summary>
	/// Verifies that no adopted folder holds a user text written in code.
	/// </summary>
	[Fact]
	public void AdoptedFolders_ShouldHoldNoUserTextInCode()
	{
		var report = SourceTextScanner.Scan(RepositoryRoot.Find(), AdoptedFolders.Paths);

		output.WriteLine($"not-user-text markers: {report.MarkerCount}");
		report.Findings.Select(finding => finding.ToString()).Should().BeEmpty();
	}
	#endregion
}
