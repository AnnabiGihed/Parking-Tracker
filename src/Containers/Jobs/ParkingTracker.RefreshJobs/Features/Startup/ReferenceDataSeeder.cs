using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Commands.PublishDataset;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;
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
///              job, is newer than the seed, and the seeder must never put the old file back over it. The curated vehicle makes are
///              the exception (ADR-0048), and so are the rules of the low-emission zone: no job rebuilds them, so the seed file is the only
///              author of those datasets, and they are published again on every start; an equal file is answered as unchanged, which only moves the verification forward, and a
///              reviewed change of the file becomes a new snapshot. The publication goes through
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
	/// Publishes the seed of every reference source that has no published snapshot, and the seeds of the vehicle makes and of the
	/// low-emission zone rules whenever their content differs from the published one.
	/// </summary>
	/// <param name="cancellationToken">Cancels the seeding.</param>
	/// <returns>The number of sources that got a new snapshot.</returns>
	/// <exception cref="InvalidOperationException">The region is not seeded, or a seed was not published.</exception>
	/// <exception cref="InvalidDataException">A seed file is missing or malformed.</exception>
	public async Task<int> SeedAsync(CancellationToken cancellationToken)
	{
		var seeded = 0;
		foreach (var seed in Seeds())
		{
			if (await SeedAsync(seed, cancellationToken).ConfigureAwait(false))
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
	/// <returns>The seeds; the files are read here, so a broken file stops the start-up work.</returns>
	private static IEnumerable<ReferenceSeed> Seeds()
	{
		yield return new ReferenceSeed(
			SourceKind.Municipalities,
			new SeedDownload<Municipality>(
				SourceKind.Municipalities,
				ReferenceSeedReader.ReadMunicipalities(),
				(stager, id, rows, token) => stager.StageMunicipalitiesAsync(id, rows, token)),
			PublishedAgain: false);
		yield return new ReferenceSeed(
			SourceKind.CitySectors,
			new SeedDownload<SectorDefinition>(
				SourceKind.CitySectors,
				ReferenceSeedReader.ReadCitySectors(),
				(stager, id, rows, token) => stager.StageCitySectorsAsync(id, rows, token)),
			PublishedAgain: false);
		yield return new ReferenceSeed(
			SourceKind.ToleranceSectors,
			new SeedDownload<SectorDefinition>(
				SourceKind.ToleranceSectors,
				ReferenceSeedReader.ReadToleranceSectors(),
				(stager, id, rows, token) => stager.StageToleranceSectorsAsync(id, rows, token)),
			PublishedAgain: false);
		yield return new ReferenceSeed(
			SourceKind.VehicleMakes,
			new SeedDownload<VehicleMakeEntry>(
				SourceKind.VehicleMakes,
				ReferenceSeedReader.ReadVehicleMakes(),
				(stager, id, rows, token) => stager.StageVehicleMakesAsync(id, rows, token)),
			PublishedAgain: true);
		yield return new ReferenceSeed(
			SourceKind.LowEmissionZoneRules,
			new SeedDownload<LowEmissionRuleEntry>(
				SourceKind.LowEmissionZoneRules,
				ReferenceSeedReader.ReadLowEmissionZoneRules(),
				(stager, id, rows, token) => stager.StageLowEmissionZoneRulesAsync(id, rows, token)),
			PublishedAgain: true);
	}

	/// <summary>
	/// Publishes one seed when its source has no published snapshot, or, for a seed that is published again, whenever it differs.
	/// </summary>
	/// <param name="seed">The seed.</param>
	/// <param name="cancellationToken">Cancels the publication.</param>
	/// <returns><see langword="true"/> when the seed became a new snapshot; <see langword="false"/> when the source was left as it was.</returns>
	/// <exception cref="InvalidOperationException">The region is not seeded, or the seed was not published.</exception>
	private async Task<bool> SeedAsync(ReferenceSeed seed, CancellationToken cancellationToken)
	{
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var region = await scope.ServiceProvider.GetRequiredService<ICoverageAreaRepository>().FindByCodeAsync(AreaCode.Region, cancellationToken).ConfigureAwait(false)
				?? throw new InvalidOperationException("The reference data cannot be seeded: the region is not a coverage area."); // not-user-text: diagnostic of the jobs host, logged and never shown
			var isPublished = region.Datasets.Any(dataset => dataset.Source == seed.Source);
			if (!seed.PublishedAgain && isPublished)
			{
				LogKept(seed.Source);
				return false;
			}

			var result = await scope.ServiceProvider.GetRequiredService<ISender>()
				.Send(new PublishDatasetCommand(null, AreaCode.RegionValue, seed.Download), cancellationToken)
				.ConfigureAwait(false);
			var isAccepted = result.IsSuccess && IsAccepted(seed, result.Value.Outcome);
			if (!isAccepted && isPublished)
			{
				// The published makes or rules still serve every phone, so a refused new seed (for example a trim the publication guard
				// stops) must not stop the jobs host; the refused snapshot waits for an approval in the admin app.
				LogRefused(seed.Source, result.IsFailure ? result.Error.Code : result.Value.Outcome.ToString());
				return false;
			}

			if (!isAccepted)
			{
				throw new InvalidOperationException($"The seed of {seed.Source} was not published: {(result.IsFailure ? result.Error.Code : result.Value.Outcome.ToString())}"); // not-user-text: diagnostic of the jobs host, logged and never shown
			}

			if (result.Value.Outcome == StepOutcome.Unchanged)
			{
				LogKept(seed.Source);
				return false;
			}

			LogSeeded(seed.Source, result.Value.Rows);
			return true;
		}
	}

	/// <summary>
	/// Tells whether the outcome of a publication is one the seed expects.
	/// </summary>
	/// <param name="seed">The seed.</param>
	/// <param name="outcome">What happened to the source.</param>
	/// <returns><see langword="true"/> for a published snapshot, and for an unchanged one when the seed is published again.</returns>
	private static bool IsAccepted(ReferenceSeed seed, StepOutcome outcome)
	{
		return outcome == StepOutcome.Published || (seed.PublishedAgain && outcome == StepOutcome.Unchanged);
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One reference source with the rows of its seed file and whether the seed is published again on every start.
	/// </summary>
	/// <param name="Source">The source.</param>
	/// <param name="Download">The seed rows.</param>
	/// <param name="PublishedAgain"><see langword="true"/> when the seed file is the only author of the dataset, so a changed file must reach the server.</param>
	private sealed record ReferenceSeed(SourceKind Source, IDatasetDownload Download, bool PublishedAgain);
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

	/// <summary>
	/// Logs a seed that is published again and was refused, while the published dataset stays in use.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="reason">The error code or the outcome of the publication.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "Reference data {Source}: the changed seed was not published ({Reason}), the published dataset stays in use")]
	private partial void LogRefused(SourceKind source, string reason);
	#endregion
}
