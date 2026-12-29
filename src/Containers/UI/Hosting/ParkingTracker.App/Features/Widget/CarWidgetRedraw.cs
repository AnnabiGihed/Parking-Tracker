using Android.Content;
using Microsoft.Extensions.DependencyInjection;
using ParkingTracker.App.Features.ParkingDetection;
using ParkingTracker.Application.Features.Cars.Services.Widget;

namespace ParkingTracker.App.Features.Widget;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Draws the widget from a broadcast and keeps the process alive meanwhile, within the limit of <c>BroadcastWork</c>.
/// </summary>
internal static class CarWidgetRedraw
{
	#region Public Methods
	/// <summary>
	/// Asks the updater for a new drawing and finishes the broadcast when it is done or the limit passed.
	/// </summary>
	/// <param name="receiver">The receiver that got the broadcast.</param>
	public static void Run(BroadcastReceiver receiver)
	{
		if (IPlatformApplication.Current?.Services is not { } services)
		{
			return;
		}

		var pending = receiver.GoAsync();
		_ = FinishAfterAsync(services.GetRequiredService<ICarWidgetUpdater>().RefreshAsync(), pending);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Finishes the broadcast after the work.
	/// </summary>
	/// <param name="work">The drawing, which reports its own failures.</param>
	/// <param name="pending">The handle that keeps the process alive.</param>
	/// <returns>A task that completes when the broadcast is finished.</returns>
	private static async Task FinishAfterAsync(Task work, BroadcastReceiver.PendingResult? pending)
	{
		await BroadcastWork.WaitWithinLimitAsync(work).ConfigureAwait(false);
		pending?.Finish();
	}
	#endregion
}
