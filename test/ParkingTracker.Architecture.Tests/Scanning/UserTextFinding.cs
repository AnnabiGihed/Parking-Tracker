namespace ParkingTracker.Architecture.Tests.Scanning;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One user text found written in source code, with where it is and which rule flagged it.
/// </summary>
/// <param name="File">The path of the file, as given to the scanner.</param>
/// <param name="Line">The 1-based line of the text.</param>
/// <param name="Text">The text found.</param>
/// <param name="Rule">The short name of the rule that flagged it.</param>
public sealed record UserTextFinding(string File, int Line, string Text, string Rule)
{
	#region Overrides
	/// <inheritdoc />
	public override string ToString()
	{
		return $"{File}({Line}): [{Rule}] \"{Text}\"";
	}
	#endregion
}
