using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.PublishDataset;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.Municipalities;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.SectorParts;
using ParkingTracker.Domain.Features.VehicleCatalogue.ValueObjects;
using ParkingTracker.Persistence.EntityFrameworkCore.Seeding;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Features.Startup;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Publishes the reference data seed files (ADR-0043) as the first snapshot of their region source, once. A source that
///              has a published snapshot is left alone, whatever its content: a later snapshot, from a reviewed seed version or a
///              job, is newer than the seed, and the seeder must never put the old file back over it. The publication goes through
///              <see cref="PublishDatasetCommand"/> without a run, so the same transaction, guard and verification as any refresh
///              apply; the seed is not a refresh and records no step. It runs in the start-up work, before the Hangfire server
///              starts, so no job can read the reference data before it exists.
/// </summary>
public sealed partial class ReferenceDataSeeder
{
	#region Fields
	/// <summary>
	/// Opens one scope per source.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ReferenceDataSeeder> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ReferenceDataSeeder"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens one scope per source.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ReferenceDataSeeder(IServiceScopeFactory scopeFactory, ILogger<ReferenceDataSeeder> logger)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopeFactory = scopeFactory;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Publishes the seed of every reference source that has no published snapshot.
	/// </summary>
	/// <param name="cancellationToken">Cancels the seeding.</param>
	/// <returns>The number of sources that were seeded.</returns>
	/// <exception cref="InvalidOperationException">The region is not seeded, or a seed was not published.</exception>
	/// <exception cref="InvalidDataException">A seed file is missing or malformed.</exception>
	public async Task<int> SeedAsync(CancellationToken cancellationToken)
	{
		var seeded = 0;
		foreach (var seed in Seeds())
		{
			if (await SeedOnceAsync(seed.Source, seed.Download, cancellationToken).ConfigureAwait(false))
			{
				seeded++;
			}
		}

		return seeded;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Lists the seed of each reference source, in the order they are published.
	/// </summary>
	/// <returns>The sources with their downloads; the files are read here, so a broken file stops the start-up work.</returns>
	private static IEnumerable<(SourceKind Source, IDatasetDownload Download)> Seeds()
	{
		yield return (SourceKind.Municipalities, new SeedDownload<Municipality>(
			SourceKind.Municipalities,
			ReferenceSeedReader.ReadMunicipalities(),
			(stager, id, rows, token) => stager.StageMunicipalitiesAsync(id, rows, token)));
		yield return (SourceKind.CitySectors, new SeedDownload<SectorDefinition>(
			SourceKind.CitySectors,
			ReferenceSeedReader.ReadCitySectors(),
			(stager, id, rows, token) => stager.StageCitySectorsAsync(id, rows, token)));
		yield return (SourceKind.ToleranceSectors, new SeedDownload<SectorDefinition>(
			SourceKind.ToleranceSectors,
			ReferenceSeedReader.ReadToleranceSectors(),
			(stager, id, rows, token) => stager.StageToleranceSectorsAsync(id, rows, token)));
		yield return (SourceKind.VehicleMakes, new SeedDownload<VehicleMakeEntry>(
			SourceKind.VehicleMakes,
			ReferenceSeedReader.ReadVehicleMakes(),
			(stager, id, rows, token) => stager.StageVehicleMakesAsync(id, rows, token)));
	}

	/// <summary>
	/// Publishes one seed when its source has no published snapshot.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="download">The seed rows.</param>
	/// <param name="cancellationToken">Cancels the publication.</param>
	/// <returns><see langword="true"/> when the seed was published; <see langword="false"/> when the source already had a snapshot.</returns>
	/// <exception cref="InvalidOperationException">The region is not seeded, or the seed was not published.</exception>
	private async Task<bool> SeedOnceAsync(SourceKind source, IDatasetDownload download, CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var region = await scope.ServiceProvider.GetRequiredService<ICoverageAreaRepository>().FindByCodeAsync(AreaCode.Region, cancellationToken).ConfigureAwait(false)
				?? throw new InvalidOperationException("The reference data cannot be seeded: the region is not a coverage area.");
			if (region.Datasets.Any(dataset => dataset.Source == source))
			{
				LogKept(source);
				return false;
			}

			var result = await scope.ServiceProvider.GetRequiredService<ISender>()
				.Send(new PublishDatasetCommand(null, AreaCode.RegionValue, download), cancellationToken)
				.ConfigureAwait(false);
			if (result.IsFailure || result.Value.Outcome != StepOutcome.Published)
			{
				throw new InvalidOperationException($"The seed of {source} was not published: {(result.IsFailure ? result.Error.Code : result.Value.Outcome.ToString())}");
			}

			LogSeeded(source, result.Value.Rows);
			return true;
		}
	}
	#endregion

	#region Logging
	/// <summary>
	/// Logs a source that already had a published snapshot.
	/// </summary>
	/// <param name="source">The source.</param>
	[LoggerMessage(Level = LogLevel.Debug, Message = "Reference data {Source} already published, the seed is left out")]
	private partial void LogKept(SourceKind source);

	/// <summary>
	/// Logs a source that was seeded.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="rows">The number of rows published.</param>
	[LoggerMessage(Level = LogLevel.Information, Message = "Reference data {Source} seeded with {Rows} rows")]
	private partial void LogSeeded(SourceKind source, int rows);
	#endregion
}
