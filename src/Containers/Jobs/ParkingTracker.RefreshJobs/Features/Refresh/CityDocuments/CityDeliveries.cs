using ParkingTracker.Backend.Application.Features.Administration.Commands.RequestRefresh;
using ParkingTracker.Backend.Application.Features.CityDocuments.Abstractions;
using ParkingTracker.Backend.Application.Features.CityDocuments.Models;
using ParkingTracker.Backend.Application.Features.CoverageAreas.Abstractions;
using ParkingTracker.Domain.Features.CoverageAreas.Aggregates;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using ParkingTracker.RefreshJobs.Features.Upstream;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.RefreshJobs.Features.Refresh.CityDocuments;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The delivery of the City documents by the admin's phone as the jobs host uses it (ADR-0053). A download reads a delivery
///              only when every expected document is there and still valid, so documents are never mixed with the City's website;
///              expired documents are deleted then. After a run that used the delivery succeeded, the City sectors rebuild starts the
///              documents check, and the documents check deletes the delivery. A check can also run before the rebuild (scheduled,
///              or "Run now"), so it deletes the delivery only when the City sectors were verified since the delivery arrived;
///              otherwise the delivery stays for the pending rebuild, which asks for the check again.
/// </summary>
public sealed class CityDeliveries
{
	#region Fields
	/// <summary>
	/// Opens one scope per use of the database.
	/// </summary>
	private readonly IServiceScopeFactory scopeFactory;

	/// <summary>
	/// Lists the expected documents.
	/// </summary>
	private readonly CityDocumentSources sources;

	/// <summary>
	/// Reads the City's website when there is no delivery.
	/// </summary>
	private readonly UpstreamPageReader website;

	/// <summary>
	/// The clock that decides which documents expired.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<CityDeliveries> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CityDeliveries"/> class.
	/// </summary>
	/// <param name="scopeFactory">Opens one scope per use of the database.</param>
	/// <param name="sources">Lists the expected documents.</param>
	/// <param name="website">Reads the City's website when there is no delivery.</param>
	/// <param name="clock">The clock that decides which documents expired.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CityDeliveries(IServiceScopeFactory scopeFactory, CityDocumentSources sources, UpstreamPageReader website, TimeProvider clock, ILogger<CityDeliveries> logger)
	{
		ArgumentNullException.ThrowIfNull(scopeFactory);
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(website);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(logger);
		this.scopeFactory = scopeFactory;
		this.sources = sources;
		this.website = website;
		this.clock = clock;
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Chooses where a run reads the City documents: the complete delivery when there is one, the City's website otherwise.
	/// </summary>
	/// <param name="cancellationToken">Cancels the reads.</param>
	/// <returns>The reader of the run.</returns>
	public async Task<ICityDocumentReader> OpenReaderAsync(CancellationToken cancellationToken)
	{
		IReadOnlyList<CityDocumentUpload> received;
		var scope = scopeFactory.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var uploads = scope.ServiceProvider.GetRequiredService<ICityDocumentUploads>();
			var expiredAt = clock.GetUtcNow() - CityDocumentDelivery.Lifetime;
			await uploads.DeleteAsync(expiredAt, cancellationToken).ConfigureAwait(false);
			received = await uploads.ReadAsync(expiredAt, cancellationToken).ConfigureAwait(false);
		}

		if (received.Count == 0)
		{
			return website;
		}

		var expected = await sources.ReadUrlsAsync(cancellationToken).ConfigureAwait(false);
		var delivery = received.Where(document => expected.Contains(document.Url, StringComparer.Ordinal)).ToList();
		return delivery.Count == expected.Count ? new DeliveredCityDocuments(delivery) : website;
	}

	/// <summary>
	/// Takes the next step after a run that used a delivery succeeded: after the City sectors rebuild, asks for the documents check;
	/// after the documents check, deletes the delivery when the City sectors were verified since it arrived. A failure is logged and
	/// never changes the run: the delivery expires anyway.
	/// </summary>
	/// <param name="plan">The plan of the run.</param>
	/// <param name="runId">The identifier of the run, which makes the request of the check.</param>
	/// <param name="deliveredAt">When the newest document of the delivery was received.</param>
	/// <param name="cancellationToken">Cancels the work.</param>
	/// <returns>A task that completes when the step was taken or its failure logged.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
	public async Task ContinueAsync(RefreshPlan plan, Guid runId, DateTimeOffset deliveredAt, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(plan);
		try
		{
			var scope = scopeFactory.CreateAsyncScope();
			await using (scope.ConfigureAwait(false))
			{
				if (plan.Job == RefreshJob.CityDocuments)
				{
					if (await SectorsVerifiedSinceAsync(scope.ServiceProvider, deliveredAt, cancellationToken).ConfigureAwait(false))
					{
						await scope.ServiceProvider.GetRequiredService<ICityDocumentUploads>().DeleteAsync(deliveredAt, cancellationToken).ConfigureAwait(false);
					}

					return;
				}

				var request = new RequestRefreshCommand(Guid.Empty, runId, CoverageArea.CityOfBrusselsCode, RefreshJob.CityDocuments);
				var requested = await scope.ServiceProvider.GetRequiredService<ISender>().Send(request, cancellationToken).ConfigureAwait(false);
				if (requested.IsFailure)
				{
					RefreshRunLog.DeliveryNotContinued(logger, null, runId, requested.Error.Code);
				}
			}
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			RefreshRunLog.DeliveryNotContinued(logger, exception, runId, exception.GetType().Name);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether the City sectors of the region were verified at or after a moment, so the rebuild no longer needs the delivery.
	/// </summary>
	/// <param name="services">The services of the scope.</param>
	/// <param name="moment">When the newest document of the delivery was received.</param>
	/// <param name="cancellationToken">Cancels the read.</param>
	/// <returns><see langword="true"/> when the sectors were verified since then.</returns>
	private static async Task<bool> SectorsVerifiedSinceAsync(IServiceProvider services, DateTimeOffset moment, CancellationToken cancellationToken)
	{
		var region = await services.GetRequiredService<ICoverageAreaRepository>().FindByCodeAsync(AreaCode.Region, cancellationToken).ConfigureAwait(false);
		var sectors = region?.Datasets.FirstOrDefault(dataset => dataset.Source == SourceKind.CitySectors);
		return sectors is not null && sectors.VerifiedAtUtc >= moment.UtcDateTime;
	}
	#endregion
}
