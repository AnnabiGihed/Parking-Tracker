namespace ParkingTracker.Application.Features.Shared.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : Port to the clipboard of the phone for personal text such as a number plate. The text is marked as sensitive, so that
///              the phone hides it in the preview it shows after a copy. The app itself keeps no copy.
/// </summary>
public interface ISensitiveClipboard
{
	#region Methods
	/// <summary>
	/// Puts a text on the clipboard, replacing what was there.
	/// </summary>
	/// <param name="text">The text to copy.</param>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns><see langword="true"/> when the phone confirms the copy on screen by itself; <see langword="false"/> when the app has to tell the user.</returns>
	/// <exception cref="ArgumentException"><paramref name="text"/> is empty.</exception>
	/// <exception cref="InvalidOperationException">The phone has no clipboard service.</exception>
	Task<bool> CopyAsync(string text, CancellationToken cancellationToken = default);
	#endregion
}
