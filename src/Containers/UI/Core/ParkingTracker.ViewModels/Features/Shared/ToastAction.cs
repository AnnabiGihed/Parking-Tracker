namespace ParkingTracker.ViewModels.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The one action a toast can offer next to its message, for example "Undo": the label of its button and what runs
///              when the user taps it.
/// </summary>
/// <param name="Label">The text of the button.</param>
/// <param name="Callback">What runs when the user taps the button.</param>
public sealed record ToastAction(string Label, Func<Task> Callback);
