using ParkingTracker.Backend.Application.Features.CityDocuments.Models;

namespace ParkingTracker.Backend.Application.Features.CityDocuments.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the documents of the City of Brussels the admin's phone delivered and the jobs host has not used yet
///              (ADR-0053), one per address.
/// </summary>
public interface ICityDocumentUploads
{
	#region Methods
	/// <summary>
	/// Reads the addresses of the documents received after a moment, without their content.
	/// </summary>
	/// <param name="moment">Documents received at or before this moment are left out.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The addresses.</returns>
	Task<IReadOnlyList<string>> ReadAddressesAsync(DateTimeOffset moment, CancellationToken cancellationToken = default);

	/// <summary>
	/// Reads the documents received after a moment with their content, in one consistent read.
	/// </summary>
	/// <param name="moment">Documents received at or before this moment are left out.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns>The documents.</returns>
	Task<IReadOnlyList<CityDocumentUpload>> ReadAsync(DateTimeOffset moment, CancellationToken cancellationToken = default);

	/// <summary>
	/// Adds a document, or replaces the one of the same address; the unit of work saves it.
	/// </summary>
	/// <param name="upload">The document.</param>
	/// <param name="cancellationToken">Cancels the read of the replaced row.</param>
	/// <returns>A task that completes when the change is tracked.</returns>
	Task SaveAsync(CityDocumentUpload upload, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes at once, outside the unit of work, the documents received at or before a moment.
	/// </summary>
	/// <param name="moment">The latest moment of reception that is deleted.</param>
	/// <param name="cancellationToken">Cancels the delete.</param>
	/// <returns>A task that completes when the rows are gone.</returns>
	Task DeleteAsync(DateTimeOffset moment, CancellationToken cancellationToken = default);
	#endregion
}
