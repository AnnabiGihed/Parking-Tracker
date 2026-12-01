using ParkingTracker.Application.Features.ParkingDetection.Abstractions;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.App.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The <see cref="IAppVisibility"/> of the phone: the app is on screen from the moment its window is activated until it
///              is deactivated or stopped, as reported by <see cref="HostApplication"/>. It starts as not visible, because the
///              background service can run while no window exists; the window activation at launch makes it visible.
/// </summary>
public sealed class AppVisibility : IAppVisibility
{
	#region Fields
	/// <summary>
	/// Whether the window is active; written by the main thread, read by the thread of the background loop.
	/// </summary>
	private volatile bool visible;
	#endregion

	#region Properties
	/// <inheritdoc />
	public bool IsVisible => visible;
	#endregion

	#region Events
	/// <summary>
	/// Occurs when the app came on screen or went off screen; the flag is <see langword="true"/> when it is on screen now. The
	/// on-screen position following stops and starts with it, so that the GPS does not run while the phone is in a pocket.
	/// </summary>
	public event EventHandler<ValueEventArgs<bool>>? Changed;
	#endregion

	#region Public Methods
	/// <summary>
	/// Records that the window became active: the app is in front of the user.
	/// </summary>
	public void MarkVisible()
	{
		if (visible)
		{
			return;
		}

		visible = true;
		Changed?.Invoke(this, new ValueEventArgs<bool>(true));
	}

	/// <summary>
	/// Records that the window became inactive or stopped: the app is no longer in front of the user.
	/// </summary>
	public void MarkHidden()
	{
		if (!visible)
		{
			return;
		}

		visible = false;
		Changed?.Invoke(this, new ValueEventArgs<bool>(false));
	}
	#endregion
}
