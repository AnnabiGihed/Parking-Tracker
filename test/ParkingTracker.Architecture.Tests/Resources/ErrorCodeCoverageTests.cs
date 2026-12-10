namespace ParkingTracker.Architecture.Tests.Resources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Guards the texts of the API problem answers (ADR-0044, section 5): every error code that <c>ParkingTracker.Domain</c> and <c>ParkingTracker.Backend.Application</c> declare has an entry in <c>ErrorTexts.resx</c> of the API host, so no answer falls back to the generic text for want of a line; and the reader of the codes itself reads literals, constants and both forms of creation.
/// </summary>
public sealed class ErrorCodeCoverageTests
{
	#region Constants
	/// <summary>
	/// The folders whose <c>*Errors</c> classes declare the codes the API sends, relative to the repository root.
	/// </summary>
	private static readonly string[] ErrorFolders = ["src/Core/ParkingTracker.Domain", "src/Core/ParkingTracker.Backend.Application"];

	/// <summary>
	/// The neutral resource file of the error texts, relative to the repository root.
	/// </summary>
	private const string ErrorTextsPath = "src/Containers/API/ParkingTracker.ApiService/Resources/ErrorTexts.resx";
	#endregion

	#region Repository Tests
	/// <summary>
	/// Verifies that every declared error code has an entry in the neutral error texts.
	/// </summary>
	[Fact]
	public void EveryDeclaredErrorCode_ShouldHaveAnErrorText()
	{
		var root = RepositoryRoot.Find();
		var sources = ErrorFolders
			.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*Errors.cs", SearchOption.AllDirectories))
			.Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
			.Select(File.ReadAllText)
			.ToList();
		var codes = ErrorCodeReader.Read(sources);
		var entries = ResourceParity.ReadEntries(File.ReadAllText(Path.Combine(root, ErrorTextsPath)));

		codes.Should().HaveCountGreaterThan(60, "the reader must find the errors of the repository");
		codes.Where(code => !entries.ContainsKey(code)).Should().BeEmpty("each code needs its text in ErrorTexts.resx and the French and Dutch files");
	}
	#endregion

	#region Reader Tests
	/// <summary>
	/// Verifies that the reader reads a literal code and a code given as a constant of the same sources, with the implicit and the
	/// explicit creation, and skips fields that are not errors or not in an errors class.
	/// </summary>
	[Fact]
	public void Reader_ShouldReadLiteralsAndConstantsOfBothForms()
	{
		const string errors = """
			public static class SampleErrors
			{
				public const string BusyCode = "Sample.Busy";
				public static readonly Error First = new("Sample.First", "A message.");
				public static readonly Error Second = new Error("Sample.Second", "Another message.");
				public static readonly Error Busy = new(BusyCode, "Busy.");
				public static readonly Error Shared = new(Codes.GuardValue, "Guard.");
				public static readonly string NotAnError = "Sample.NotAnError";
				public static Error Dynamic(string reason) => new("Sample.Dynamic", reason);
			}
			""";
		const string other = """
			public static class Codes
			{
				public const string GuardValue = "Sample.Guard";
			}
			public static class NotErrorsHolder
			{
				public static readonly Error Outside = new("Sample.Outside", "Not in an errors class.");
			}
			""";

		var codes = ErrorCodeReader.Read([errors, other]);

		codes.Should().Equal("Sample.First", "Sample.Second", "Sample.Busy", "Sample.Guard");
	}
	#endregion
}
