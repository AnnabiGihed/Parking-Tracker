using Microsoft.AspNetCore.Components;
using ParkingTracker.AdminWeb.Features.Shared.Components;
using ParkingTracker.Contracts.Features.Admin;

namespace ParkingTracker.AdminWeb.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The detail of one refresh run: its summary and the step of each source it fetched (outcome, requests, rows, bytes,
///              duration, failure). An unknown run, or a failure of the API, is shown as a notice. The run is read again when the
///              route parameter changes.
/// </summary>
public sealed partial class RunDetailPage : AdminPageBase
{
	#region Parameters
	/// <summary>
	/// Gets or sets the identifier of the run, from the route.
	/// </summary>
	[Parameter]
	public Guid Id { get; set; }
	#endregion

	#region Fields
	/// <summary>
	/// The run last read, or <see langword="null"/> before the first read or after a failure.
	/// </summary>
	private RefreshRunDetailResponse? detail;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override async Task OnParametersSetAsync()
	{
		detail = await LoadAsync(token => Api.GetRunAsync(Id, token)).ConfigureAwait(true);
	}
	#endregion
}
