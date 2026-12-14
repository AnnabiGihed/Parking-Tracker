namespace ParkingTracker.ViewModels.Features.ParkingDetection;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One line of the detection diagnostics list as the screen draws it: the time of day and the event in words, in the language
///              of the screen. It holds text only, never a position.
/// </summary>
/// <param name="Time">The local time of day of the event.</param>
/// <param name="Text">The event in words.</param>
public sealed record DiagnosticsLine(string Time, string Text);
