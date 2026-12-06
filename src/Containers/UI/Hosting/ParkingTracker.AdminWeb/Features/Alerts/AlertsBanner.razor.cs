using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using ParkingTracker.AdminWeb.Features.AdminApi;

namespace ParkingTracker.AdminWeb.Features.Alerts;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The banner on every page: how many alerts are open, with a link to the list, or the reason the alerts could not be
///              read. It reads the alerts when the layout starts and after each navigation, so a problem shows within one click. A
///              failure of the API is shown as a notice and never stops the page under it.
/// </summary>
public sealed partial class AlertsBanner : ComponentBase, IDisposable
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the admin API client.
	/// </summary>
	[Inject]
	private IAdminApiClient Api { get; set; } = default!;

	/// <summary>
	/// Gets or sets the navigation manager.
	/// </summary>
	[Inject]
	private NavigationManager Navigation { get; set; } = default!;
	#endregion

	#region Fields
	/// <summary>
	/// Cancels the read when the banner is disposed.
	/// </summary>
	private readonly CancellationTokenSource lifetime = new();

	/// <summary>
	/// The number of open alerts.
	/// </summary>
	private int count;

	/// <summary>
	/// Why the alerts could not be read, or <see langword="null"/>.
	/// </summary>
	private string? failure;
	#endregion

	#region Lifecycle Methods
	/// <inheritdoc />
	protected override async Task OnInitializedAsync()
	{
		Navigation.LocationChanged += OnLocationChanged;
		await ReloadAsync().ConfigureAwait(true);
	}
	#endregion

	#region Event Handlers
	/// <summary>
	/// Reads the alerts again after a navigation.
	/// </summary>
	/// <param name="sender">The navigation manager.</param>
	/// <param name="e">The new location.</param>
	private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
	{
		_ = InvokeAsync(ReloadAsync);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the alerts and keeps the count or the reason of the failure.
	/// </summary>
	/// <returns>A task that completes when the banner is up to date.</returns>
	private async Task ReloadAsync()
	{
		try
		{
			var result = await Api.GetAlertsAsync(lifetime.Token).ConfigureAwait(true);
			failure = result.IsFailure ? result.Error.Message : null;
			count = result.IsSuccess ? result.Value.Alerts.Count : 0;
		}
		catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
		{
			return;
		}

		StateHasChanged();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		Navigation.LocationChanged -= OnLocationChanged;
		lifetime.Cancel();
		lifetime.Dispose();
	}
	#endregion
}
