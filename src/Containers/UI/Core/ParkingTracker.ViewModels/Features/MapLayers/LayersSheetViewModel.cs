using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.ViewModels.Features.MapLayers;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Whether the map layers sheet (ui-design.md screen 11) is open. The switches themselves belong to the
///              <see cref="MapLayersViewModel"/>. The sheet is drawn by a <c>DialogBridge</c> through <see cref="IDialogViewModel"/>, so
///              this class never references Radzen.
/// </summary>
public sealed class LayersSheetViewModel : ViewModelBase, IDialogViewModel
{
	#region Properties
	/// <inheritdoc />
	public bool IsOpen { get; private set; }
	#endregion

	#region Public Methods
	/// <summary>
	/// Opens the sheet.
	/// </summary>
	public void Open()
	{
		IsOpen = true;
		NotifyChanged();
	}

	/// <inheritdoc />
	public void Close()
	{
		IsOpen = false;
		NotifyChanged();
	}
	#endregion
}
