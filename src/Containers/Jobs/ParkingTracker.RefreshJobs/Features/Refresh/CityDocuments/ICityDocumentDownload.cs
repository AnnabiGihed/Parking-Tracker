using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;

namespace ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : A download of City documents, which the pipeline asks where its documents came from (ADR-0053).
/// </summary>
public interface ICityDocumentDownload : IDatasetDownload
{
	#region Properties
	/// <summary>
	/// Gets when the newest document of the delivery was received, or <see langword="null"/> when the documents come from the City's website.
	/// </summary>
	DateTimeOffset? DeliveredAtUtc { get; }
	#endregion
}
