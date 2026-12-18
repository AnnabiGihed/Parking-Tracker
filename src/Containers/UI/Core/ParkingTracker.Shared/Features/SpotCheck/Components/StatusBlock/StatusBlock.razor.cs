using Microsoft.AspNetCore.Components;
using ParkingTracker.ViewModels.Features.SpotCheck;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.SpotCheck.Status;

namespace ParkingTracker.Shared.Features.SpotCheck.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The verdict banner at the top of the Home page (ui-design.md section 4.1): a full-width block filled with the tone of the
///              answer, with the icon, the title in <c>.hero-title</c>, the "why" line in <c>.hero-sub</c> (the classes the emulator test
///              reads), the "until" line and the freshness. It is a live region, so that TalkBack reads a new answer. A tap on the banner, or on the
///              chevron button (<c>#detailsBtn</c>), opens the spot details sheet while the banner holds an answer. When the check failed
///              for lack of a network it offers "Try again". The texts are plain and escaped by Razor.
/// </summary>
public sealed partial class StatusBlock : ViewModelComponent<SpotCheckViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the spot details sheet, which a tap on the banner opens.
	/// </summary>
	[Inject]
	public SpotDetailsViewModel Details { get; set; } = null!;
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles a tap on the banner or on the chevron button: opens the spot details, when there is an answer to explain.
	/// </summary>
	private void OnOpenDetails() => Details.Open();

	/// <summary>
	/// Handles "Try again": checks the place again.
	/// </summary>
	/// <returns>A task that completes when the check ended.</returns>
	private Task OnRetryAsync() => ViewModel.RetryAsync();
	#endregion

	#region Private Helpers
	/// <summary>
	/// Gets the CSS classes of the banner: its tone, and <c>idle</c> or <c>checking</c> for the states without an answer.
	/// </summary>
	/// <param name="status">The status shown.</param>
	/// <returns>The classes.</returns>
	private static string BannerClass(SpotStatusView status)
	{
		if (status.IsIdle)
		{
			return $"banner {status.ColourKey} idle";
		}

		return status.IsBusy ? $"banner {status.ColourKey} checking" : $"banner {status.ColourKey}";
	}
	#endregion
}
