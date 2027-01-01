using Android.Content;
using Android.OS;
using Microsoft.Maui.ApplicationModel;
using ParkingTracker.Application.Features.Shared.Abstractions;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 01-2027
/// Purpose     : The <see cref="ISensitiveClipboard"/> of the phone over the Android clipboard. MAUI's own clipboard cannot mark a text as
///              sensitive, which hides it in the preview that Android 13 and later show after a copy.
/// </summary>
public sealed class AndroidSensitiveClipboard : ISensitiveClipboard
{
	#region Constants
	/// <summary>
	/// The value of <c>ClipDescription.EXTRA_IS_SENSITIVE</c>, written out because the constant exists only from Android 13 while Android
	/// advises to set the flag on every version.
	/// </summary>
	private const string SensitiveExtra = "android.content.extra.IS_SENSITIVE";

	/// <summary>
	/// The first Android version (13) that confirms a copy on screen by itself.
	/// </summary>
	private const int FirstVersionThatConfirms = 33;
	#endregion

	#region ISensitiveClipboard Implementation
	/// <inheritdoc />
	/// <remarks>The cancellation token is not used: the copy is a single call to the system.</remarks>
	public Task<bool> CopyAsync(string text, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(text);
		return MainThread.InvokeOnMainThreadAsync(() => Copy(text));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Puts the text on the clipboard, marked as sensitive.
	/// </summary>
	/// <param name="text">The text to copy.</param>
	/// <returns><see langword="true"/> when Android confirms the copy on screen by itself.</returns>
	/// <exception cref="InvalidOperationException">The phone has no clipboard service.</exception>
	private static bool Copy(string text)
	{
		var clipboard = Platform.AppContext.GetSystemService(Context.ClipboardService) as ClipboardManager
			?? throw new InvalidOperationException("The clipboard service of the phone is not available.");
		var clip = ClipData.NewPlainText(string.Empty, text)!; // the binding says nullable, but Android always returns a new clip
		if (OperatingSystem.IsAndroidVersionAtLeast(24) && clip.Description is { } description)
		{
			var extras = new PersistableBundle();
			extras.PutBoolean(SensitiveExtra, true);
			description.Extras = extras;
		}

		clipboard.PrimaryClip = clip;
		return OperatingSystem.IsAndroidVersionAtLeast(FirstVersionThatConfirms);
	}
	#endregion
}
