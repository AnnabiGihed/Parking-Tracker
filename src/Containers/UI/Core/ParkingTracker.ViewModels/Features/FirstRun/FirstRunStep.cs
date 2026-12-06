namespace ParkingTracker.ViewModels.Features.FirstRun;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The three steps of the first-run flow (ui-design.md section 5.1), numbered as the step indicator shows them.
/// </summary>
public enum FirstRunStep
{
	/// <summary>
	/// What the app does, as four benefits.
	/// </summary>
	Welcome = 1,

	/// <summary>
	/// Why the location is needed and the button that asks for it.
	/// </summary>
	Location = 2,

	/// <summary>
	/// The residents' card, or the choice to go on without one.
	/// </summary>
	Card = 3,
}
