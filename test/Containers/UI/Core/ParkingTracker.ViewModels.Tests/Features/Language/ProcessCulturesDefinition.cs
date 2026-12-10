namespace ParkingTracker.ViewModels.Tests.Features.Language;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The collection of the tests that change the cultures every thread of the test process starts from; xUnit runs it after the
///              parallel collections, so that no other test reads a text in the wrong language.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessCulturesDefinition
{
	#region Constants
	/// <summary>
	/// The name of the collection.
	/// </summary>
	public const string Name = "Process cultures";
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ProcessCulturesDefinition"/> class; it is private because the class only carries the attribute.
	/// </summary>
	private ProcessCulturesDefinition()
	{
	}
	#endregion
}
