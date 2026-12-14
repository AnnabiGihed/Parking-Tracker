namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The result of a scan of the adopted folders: the user texts found in code and how many marker comments were met.
/// </summary>
/// <param name="Findings">The user texts found written in code.</param>
/// <param name="MarkerCount">The number of <c>not-user-text</c> markers in the scanned files.</param>
public sealed record ScanReport(IReadOnlyList<UserTextFinding> Findings, int MarkerCount);
