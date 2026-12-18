using ParkingTracker.ViewModels.Features.Shared;
using ParkingTracker.ViewModels.Features.SpotCheck.Status;

namespace ParkingTracker.ViewModels.Features.SpotCheck;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The spot details sheet (ui-design.md screen 9): the reasons, the tariff, the notes and the checks behind the answer
///              of the verdict banner. It opens only while the banner holds an answer, and it closes when the answer is replaced by a
///              new check, so that an answer that is being replaced is never kept on screen. It is drawn by a <c>DialogBridge</c>
///              through <see cref="IDialogViewModel"/>, so this class never references Radzen.
/// </summary>
public sealed class SpotDetailsViewModel : ViewModelBase, IDialogViewModel
{
	#region Fields
	/// <summary>
	/// The spot check, which holds the answer the sheet explains.
	/// </summary>
	private readonly SpotCheckViewModel spot;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="SpotDetailsViewModel"/> class.
	/// </summary>
	/// <param name="spot">The spot check, which holds the answer the sheet explains.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="spot"/> is <see langword="null"/>.</exception>
	public SpotDetailsViewModel(SpotCheckViewModel spot)
	{
		ArgumentNullException.ThrowIfNull(spot);
		this.spot = spot;

		// No unsubscription: the spot check lives as long as this one (same scoped lifetime).
		spot.Changed += OnSpotChanged;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public bool IsOpen { get; private set; }

	/// <summary>
	/// Gets a value indicating whether there is an answer to explain: not the idle banner and not a check that is running.
	/// </summary>
	public bool CanOpen => !spot.Status.IsIdle && !spot.Status.IsBusy;

	/// <summary>
	/// Gets the answer of the banner.
	/// </summary>
	public SpotStatusView Status => spot.Status;

	/// <summary>
	/// Gets the chips of the check: when it was read, where the position came from and the zone.
	/// </summary>
	public IReadOnlyList<StatusChip> Chips => spot.Chips;
	#endregion

	#region Public Methods
	/// <summary>
	/// Opens the sheet when there is an answer to explain.
	/// </summary>
	/// <returns><see langword="true"/> when the sheet opened.</returns>
	public bool Open()
	{
		if (!CanOpen)
		{
			return false;
		}

		IsOpen = true;
		NotifyChanged();
		return true;
	}

	/// <inheritdoc />
	public void Close()
	{
		IsOpen = false;
		NotifyChanged();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Closes the sheet when the answer it explains is being replaced, and otherwise draws it again with the new answer.
	/// </summary>
	/// <param name="sender">The spot check.</param>
	/// <param name="e">Not used.</param>
	private void OnSpotChanged(object? sender, EventArgs e)
	{
		if (!IsOpen)
		{
			return;
		}

		if (!CanOpen)
		{
			Close();
			return;
		}

		NotifyChanged();
	}
	#endregion
}
