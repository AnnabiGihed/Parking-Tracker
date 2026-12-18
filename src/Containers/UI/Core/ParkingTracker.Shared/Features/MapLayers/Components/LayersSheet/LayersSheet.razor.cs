using Microsoft.AspNetCore.Components;
using ParkingTracker.Shared.Features.Shared.Components;
using ParkingTracker.ViewModels.Features.MapLayers;
using ParkingTracker.ViewModels.Features.SpotCheck.Status;
using ParkingTracker.ViewModels.Resources;

namespace ParkingTracker.Shared.Features.MapLayers.Components;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The map layers sheet (ui-design.md screen 11), opened from the layers button of the map through a <c>DialogBridge</c>:
///              five switches (the card's coverage, parking spaces, roadworks and events, car parks, charging points), the legend of the
///              street colours as tone chips and the line that says what the map shows. A switch is saved by the
///              <see cref="MapLayersViewModel"/>; whether the sheet is open belongs to the <see cref="LayersSheetViewModel"/>.
/// </summary>
public sealed partial class LayersSheet : ViewModelComponent<MapLayersViewModel>
{
	#region Injected Services
	/// <summary>
	/// Gets or sets the state of the sheet: whether it is open.
	/// </summary>
	[Inject]
	public LayersSheetViewModel Sheet { get; set; } = null!;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the legend: each colour of the streets on the map, with the tone chip that carries its meaning in words. It is built on each read,
	/// so that the words follow the language the phone shows now.
	/// </summary>
	private static IReadOnlyList<LegendEntry> Legend =>
	[
		new(MapTexts.LegendFreeForYou, SpotStatusView.FreeTone),
		new(MapTexts.LegendFreeForAll, SpotStatusView.FreeTone),
		new(MapTexts.LegendFreeNow, SpotStatusView.FreeTone),
		new(MapTexts.LegendCheckNumber, SpotStatusView.CheckTone),
		new(MapTexts.LegendDisc, SpotStatusView.CheckTone),
		new(MapTexts.LegendPay, SpotStatusView.PayTone),
		new(MapTexts.LegendRedZone, SpotStatusView.PayTone),
	];
	#endregion

	#region Event Handlers
	/// <summary>
	/// Handles a switch.
	/// </summary>
	/// <param name="layer">The name of the layer.</param>
	/// <param name="isOn">Whether the switch is now on.</param>
	/// <returns>A task that completes when the layers were loaded.</returns>
	private Task OnToggleAsync(string layer, bool isOn) => ViewModel.SetLayerAsync(layer, isOn);
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One entry of the legend.
	/// </summary>
	/// <param name="Text">The words of the chip.</param>
	/// <param name="Tone">The tone of the chip: free, check or pay.</param>
	private sealed record LegendEntry(string Text, string Tone);
	#endregion
}
