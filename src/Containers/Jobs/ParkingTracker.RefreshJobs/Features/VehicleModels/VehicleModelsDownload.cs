using System.Runtime.CompilerServices;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.DatasetSnapshots.Aggregates;
using ParkingTracker.Domain.Features.VehicleCatalogue.Services;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.VehicleCatalogue;
using ParkingTracker.RefreshJobs.Features.Upstream;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.VehicleModels;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The download of the car models (ADR-0048): one aggregate request to the RDW register (<see cref="RdwModelsRequest"/>),
///              with the optional application token in its header, read as a whole under the size limit of the upstream reader and
///              parsed by <see cref="RdwModelsParser"/> against the published makes. The rows reach the stager only when the whole
///              answer was read and accepted; a service that does not answer, refuses, sends something else or reaches the row limit
///              sets <see cref="Failure"/> and gives no row, so the caller discards the snapshot and the published models stay. A
///              successful read logs how many rows were skipped or dropped and which dropped makes are the largest, which is what a
///              person needs to decide whether a make belongs in the curated makes.
/// </summary>
public sealed partial class VehicleModelsDownload : IDatasetDownload
{
	#region Fields
	/// <summary>
	/// Reads the answer.
	/// </summary>
	private readonly UpstreamPageReader reader;

	/// <summary>
	/// Resolves the makes of the register to the curated make codes.
	/// </summary>
	private readonly VehicleMakeResolver makes;

	/// <summary>
	/// The headers of the request: the application token when one is configured.
	/// </summary>
	private readonly Dictionary<string, string> headers;

	/// <summary>
	/// The service, the name of the data and the limit of time.
	/// </summary>
	private readonly SourceCall call;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger logger;

	/// <summary>
	/// The number of requests sent.
	/// </summary>
	private int requests;

	/// <summary>
	/// The number of bytes read.
	/// </summary>
	private long bytes;
	#endregion

	#region Properties
	/// <inheritdoc />
	public SourceKind Source => SourceKind.VehicleModels;

	/// <inheritdoc />
	public int Requests => requests;

	/// <inheritdoc />
	public long Bytes => bytes;

	/// <inheritdoc />
	public Error? Failure { get; private set; }
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="VehicleModelsDownload"/> class.
	/// </summary>
	/// <param name="reader">Reads the answer.</param>
	/// <param name="makes">Resolves the makes of the register to the curated make codes.</param>
	/// <param name="appToken">The application token of the service, or empty for none; it is never logged.</param>
	/// <param name="timeout">The limit of time of the request.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public VehicleModelsDownload(UpstreamPageReader reader, VehicleMakeResolver makes, string appToken, TimeSpan timeout, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(makes);
		ArgumentNullException.ThrowIfNull(appToken);
		ArgumentNullException.ThrowIfNull(logger);
		this.reader = reader;
		this.makes = makes;
		this.logger = logger;
		headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (!string.IsNullOrWhiteSpace(appToken))
		{
			headers[RdwModelsRequest.AppTokenHeader] = appToken.Trim();
		}

		call = new SourceCall(UpstreamService.Rdw, RdwModelsParser.What, timeout);
	}
	#endregion

	#region IDatasetDownload Implementation
	/// <inheritdoc />
	public Task<StagedRows> StageAsync(ISnapshotRowStager stager, DatasetSnapshotId snapshotId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(stager);
		ArgumentNullException.ThrowIfNull(snapshotId);
		return stager.StageVehicleModelsAsync(snapshotId, ReadModelsAsync(cancellationToken), cancellationToken);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Streams the models once the whole answer was read and accepted.
	/// </summary>
	/// <param name="cancellationToken">Cancels the download.</param>
	/// <returns>The models; the stream is empty when <see cref="Failure"/> is set.</returns>
	private async IAsyncEnumerable<VehicleModelEntry> ReadModelsAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		var models = await LoadAsync(cancellationToken).ConfigureAwait(false);
		if (models is null)
		{
			yield break;
		}

		foreach (var model in models)
		{
			yield return model;
		}
	}

	/// <summary>
	/// Sends the request and parses the answer.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>The models, or <see langword="null"/> when <see cref="Failure"/> was set.</returns>
	private async Task<IReadOnlyList<VehicleModelEntry>?> LoadAsync(CancellationToken cancellationToken)
	{
		_ = Interlocked.Increment(ref requests);
		var read = await reader.ReadAsync(call, RdwModelsRequest.Address(), headers, cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			Failure = read.Error;
			return null;
		}

		_ = Interlocked.Add(ref bytes, read.Value.Bytes);
		var parsed = RdwModelsParser.Parse(read.Value.Body, makes, RdwModelsRequest.RowLimit);
		if (parsed.IsFailure)
		{
			Failure = parsed.Error;
			return null;
		}

		var result = parsed.Value;
		var largestDropped = string.Join(", ", result.TopUnresolvedMakes);
		LogRead(result.Rows.Count, result.RowsRead, result.MalformedRows, result.UnresolvedRows, largestDropped);
		return result.Rows;
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs what the read of the RDW answer gave and left out.
	/// </summary>
	/// <param name="models">The number of models kept.</param>
	/// <param name="rows">The number of rows of the answer.</param>
	/// <param name="malformed">The number of rows skipped for an unusable value.</param>
	/// <param name="unresolved">The number of rows dropped because their make is not curated.</param>
	/// <param name="topUnresolved">The largest dropped makes with their registrations.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "RDW car models read: {Models} models from {Rows} rows, {Malformed} rows skipped, {Unresolved} rows of makes that are not curated, largest of those: {TopUnresolved}")]
	private partial void LogRead(int models, int rows, int malformed, int unresolved, string topUnresolved);
	#endregion
}
