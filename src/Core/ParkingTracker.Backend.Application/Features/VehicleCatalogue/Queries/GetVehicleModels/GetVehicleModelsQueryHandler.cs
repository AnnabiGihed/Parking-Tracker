using System.Security.Cryptography;
using System.Text;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.VehicleCatalogue.Errors;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.VehicleCatalogue.Queries.GetVehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetVehicleModelsQuery"/>: refuses a make code that is not well formed as a validation error, and
///              otherwise reads the published models of that make. A well-formed code that no model carries, and models that were
///              never published, give an empty answer and not an error: the phone then lets the person type the model. Car models
///              do not go stale for the phone, so no age check applies; the answer reports the moment the models were verified when
///              they are published. The entity tag is the hash of the published snapshot and the make code (a fixed marker for
///              models never published), so it changes exactly when the models are published again.
/// </summary>
public sealed class GetVehicleModelsQueryHandler : IQueryHandler<GetVehicleModelsQuery, DataAnswer<VehicleModelEntry>>
{
	#region Constants
	/// <summary>
	/// How many bytes of the hash the entity tag keeps.
	/// </summary>
	private const int TagHashBytes = 16;

	/// <summary>
	/// What the entity tag hashes in place of a snapshot identifier while the car models were never published.
	/// </summary>
	private const string UnpublishedMarker = "none";
	#endregion

	#region Fields
	/// <summary>
	/// Reads the published rows.
	/// </summary>
	private readonly IPublishedDataReader reader;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetVehicleModelsQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
	public GetVehicleModelsQueryHandler(IPublishedDataReader reader)
	{
		ArgumentNullException.ThrowIfNull(reader);
		this.reader = reader;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<VehicleModelEntry>>> Handle(GetVehicleModelsQuery request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (!VehicleMakeCodeFormat.IsValid(request.MakeCode))
		{
			return Result.Failure<DataAnswer<VehicleModelEntry>>(VehicleCatalogueErrors.MakeCodeInvalid, ResultExceptionType.ValidationError);
		}

		var makeCode = request.MakeCode!; // not null: IsValid is false for null
		var read = await reader.ReadVehicleModelsAsync(new DataQuery(AreaCode.Region), makeCode, cancellationToken).ConfigureAwait(false);
		var published = read.Sources.Count > 0 ? read.Sources[0] : null;
		var freshness = published is null
			? []
			: new List<FreshnessEntry> { new(published.Area, SourceKind.VehicleModels, published.VerifiedAtUtc, FreshnessStatus.Fresh) };
		return new DataAnswer<VehicleModelEntry>(read.Rows, freshness, TagOf(published?.SnapshotId.Value.ToString() ?? UnpublishedMarker, makeCode));
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the strong entity tag of the answer.
	/// </summary>
	/// <param name="snapshot">The published snapshot identifier, or the marker for none.</param>
	/// <param name="makeCode">The make code.</param>
	/// <returns>The tag, quoted.</returns>
	private static string TagOf(string snapshot, string makeCode)
	{
		var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{snapshot}|{makeCode}"));
		return $"\"{Convert.ToHexStringLower(hash.AsSpan(0, TagHashBytes))}\"";
	}
	#endregion
}
