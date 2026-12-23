using ParkingTracker.Backend.Application.Features.CityDocuments.Abstractions;
using ParkingTracker.Backend.Application.Features.CityDocuments.Errors;
using ParkingTracker.Backend.Application.Features.CityDocuments.Models;
using ParkingTracker.Backend.Application.Features.CityDocuments.Services;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.Infrastructure.Upstream.Features.Documents;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.CityDocuments.Commands.StoreCityDocument;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="StoreCityDocumentCommand"/> (ADR-0053): refuses an address that is not expected and a body that is
///              not a PDF, computes the SHA-256 and stores the document. The document that makes the delivery complete also asks, in the
///              same save, for the rebuild of the City sectors, through the same event an admin's request raises.
/// </summary>
public sealed class StoreCityDocumentCommandHandler : ICommandHandler<StoreCityDocumentCommand>
{
	#region Fields
	/// <summary>
	/// The expected addresses.
	/// </summary>
	private readonly CityDocumentAddresses addresses;

	/// <summary>
	/// The documents waiting to be used.
	/// </summary>
	private readonly ICityDocumentUploads uploads;

	/// <summary>
	/// The coverage areas.
	/// </summary>
	private readonly ICoverageAreaRepository areas;

	/// <summary>
	/// Saves the document and the event.
	/// </summary>
	private readonly IUnitOfWork unitOfWork;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StoreCityDocumentCommandHandler"/> class.
	/// </summary>
	/// <param name="addresses">The expected addresses.</param>
	/// <param name="uploads">The documents waiting to be used.</param>
	/// <param name="areas">The coverage areas.</param>
	/// <param name="unitOfWork">Saves the document and the event.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public StoreCityDocumentCommandHandler(CityDocumentAddresses addresses, ICityDocumentUploads uploads, ICoverageAreaRepository areas, IUnitOfWork unitOfWork, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(addresses);
		ArgumentNullException.ThrowIfNull(uploads);
		ArgumentNullException.ThrowIfNull(areas);
		ArgumentNullException.ThrowIfNull(unitOfWork);
		ArgumentNullException.ThrowIfNull(clock);
		this.addresses = addresses;
		this.uploads = uploads;
		this.areas = areas;
		this.unitOfWork = unitOfWork;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	/// <remarks>
	/// Fails with <see cref="CityDocumentErrors.UnknownAddress"/> or <see cref="CityDocumentErrors.NotAPdf"/> before anything is stored.
	/// </remarks>
	public async Task<Result> Handle(StoreCityDocumentCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		var expected = await addresses.ReadAsync(cancellationToken).ConfigureAwait(false);
		if (!expected.Contains(request.Url, StringComparer.Ordinal))
		{
			return Result.Failure(CityDocumentErrors.UnknownAddress);
		}

		using var body = new MemoryStream(request.Content, writable: false);
		var content = await DocumentFingerprint.ReadAsync(body, cancellationToken).ConfigureAwait(false);
		if (!content.IsPdf)
		{
			return Result.Failure(CityDocumentErrors.NotAPdf);
		}

		var now = clock.GetUtcNow();
		var completes = await CompletesDeliveryAsync(expected, request.Url, now, cancellationToken).ConfigureAwait(false);
		await uploads.SaveAsync(new CityDocumentUpload(request.Url, request.Content, request.ETag, request.LastModified, content.Sha256, now), cancellationToken).ConfigureAwait(false);
		if (completes)
		{
			var rebuild = await RequestRebuildAsync(now, cancellationToken).ConfigureAwait(false);
			if (rebuild.IsFailure)
			{
				return rebuild;
			}
		}

		return await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a document is the only one the delivery still lacks, so a repeat of the last document asks for nothing again.
	/// </summary>
	/// <param name="expected">The expected addresses.</param>
	/// <param name="url">The address of the document being stored.</param>
	/// <param name="now">The current moment.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns><see langword="true"/> when the document makes the delivery complete.</returns>
	private async Task<bool> CompletesDeliveryAsync(IReadOnlyList<string> expected, string url, DateTimeOffset now, CancellationToken cancellationToken)
	{
		var received = await uploads.ReadAddressesAsync(now - CityDocumentDelivery.Lifetime, cancellationToken).ConfigureAwait(false);
		var missing = expected.Except(received, StringComparer.Ordinal).ToList();
		return missing.Count == 1 && string.Equals(missing[0], url, StringComparison.Ordinal);
	}

	/// <summary>
	/// Raises the request for the rebuild of the City sectors on the region.
	/// </summary>
	/// <param name="now">The current moment.</param>
	/// <param name="cancellationToken">Cancels the read of the region.</param>
	/// <returns>Success, or a not-found failure without a region and the failure of the area.</returns>
	private async Task<Result> RequestRebuildAsync(DateTimeOffset now, CancellationToken cancellationToken)
	{
		var region = await areas.FindByCodeAsync(AreaCode.Region, cancellationToken).ConfigureAwait(false);
		return region is null
			? Result.Failure(PublicationErrors.AreaNotFound, ResultExceptionType.NotFound)
			: region.RequestRefresh(RefreshJob.CitySectors, now);
	}
	#endregion
}
