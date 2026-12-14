using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Application.Features.SpotDecisions.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port that fills the memory copy of the reference data from the JSON of the API answer instead of asking the server. Only the
///              test hooks of the emulator test use it: its session is a dummy one that the server would refuse. The copy is then never
///              revalidated during the run.
/// </summary>
public interface IReferenceDataPrimer
{
	#region Methods
	/// <summary>
	/// Replaces the memory copy with the one in the JSON.
	/// </summary>
	/// <param name="responseJson">The body of <c>GET /api/v1/reference-data</c>.</param>
	/// <returns>Success, or the failure when the JSON is not a valid answer.</returns>
	Result Prime(string responseJson);
	#endregion
}
