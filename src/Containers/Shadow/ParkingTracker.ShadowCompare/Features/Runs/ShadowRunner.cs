using Microsoft.Extensions.Options;
using ParkingTracker.Application.Features.Sectors.Abstractions;
using ParkingTracker.Application.Features.SpotDecisions.Abstractions;
using ParkingTracker.Infrastructure.PublishedDecisions;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shadow;
using ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;
using ParkingTracker.ShadowCompare.Features.Comparison;
using ParkingTracker.ShadowCompare.Features.Engines;
using ParkingTracker.ShadowCompare.Features.Points;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ShadowCompare.Features.Runs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One run of the comparison. For each point of the run (the next ones in rotation, plus a few current roadworks sites) and
///              each of three cards (none, Bruxelles, Ixelles) it asks the phone's engine twice at the same moment, once on the upstream
///              sources and once on the published data, classifies the pair and stores one row. Points are taken one after the other, so the
///              upstream sources see no burst. It writes the rows in one save at the end of the run.
/// </summary>
public sealed class ShadowRunner : IShadowRunner
{
	#region Fields
	/// <summary>
	/// Makes the scope of a run, which holds the database context and the queries.
	/// </summary>
	private readonly IServiceScopeFactory scopes;

	/// <summary>
	/// The committed points.
	/// </summary>
	private readonly IReadOnlyList<ShadowPoint> points;

	/// <summary>
	/// The settings.
	/// </summary>
	private readonly IOptions<ShadowOptions> options;

	/// <summary>
	/// The clock both engines read.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ShadowRunner"/> class.
	/// </summary>
	/// <param name="scopes">Makes the scope of a run.</param>
	/// <param name="points">The committed points.</param>
	/// <param name="options">The settings.</param>
	/// <param name="clock">The clock both engines read.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ShadowRunner(IServiceScopeFactory scopes, IReadOnlyList<ShadowPoint> points, IOptions<ShadowOptions> options, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(scopes);
		ArgumentNullException.ThrowIfNull(points);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(clock);
		this.scopes = scopes;
		this.points = points;
		this.options = options;
		this.clock = clock;
	}
	#endregion

	#region IShadowRunner Implementation
	/// <inheritdoc />
	public async Task<int> RunAsync(DateTimeOffset now, CancellationToken cancellationToken)
	{
		var settings = options.Value;
		var scope = scopes.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			var services = scope.ServiceProvider;
			var published = new PublishedDataPorts(services.GetRequiredService<ISender>());
			var reference = services.GetRequiredService<IReferenceData>();
			var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(settings.TimeZone)).DateTime);
			var roadworks = await ShadowRoadworkSites.ChooseAsync(published, settings.RoadworkSites, now, cancellationToken).ConfigureAwait(false);
			var rows = new List<ShadowComparison>();
			foreach (var point in ShadowSchedule.PointsOf(points, settings.PointsPerRun, now).Concat(roadworks))
			{
				foreach (var choice in ShadowCardChoice.For(point, today))
				{
					rows.Add(await CompareAsync(services, reference, point, choice, now, cancellationToken).ConfigureAwait(false));
				}
			}

			var context = services.GetRequiredService<ParkingDataDbContext>();
			context.Set<ShadowComparison>().AddRange(rows);
			_ = await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
			return rows.Count;
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Asks both engines about one point with one card and classifies the pair.
	/// </summary>
	/// <param name="services">The services of the run.</param>
	/// <param name="reference">The reference data of the phone.</param>
	/// <param name="point">The point.</param>
	/// <param name="choice">The card.</param>
	/// <param name="runAt">The moment of the run.</param>
	/// <param name="cancellationToken">Cancels the question.</param>
	/// <returns>The row to store.</returns>
	private async Task<ShadowComparison> CompareAsync(IServiceProvider services, IReferenceData reference, ShadowPoint point, ShadowCardChoice choice, DateTimeOffset runAt, CancellationToken cancellationToken)
	{
		var upstreamPorts = new RecordingPorts(
			services.GetRequiredService<IParkingBrusselsClient>(),
			services.GetRequiredService<IAddressPointsClient>(),
			services.GetRequiredService<IParkingRulesClient>(),
			services.GetRequiredService<IMobilityLayersClient>(),
			services.GetRequiredService<ICityDocumentsClient>());
		var published = new PublishedDataPorts(services.GetRequiredService<ISender>());
		var serverPorts = new RecordingPorts(published, published, published, published, published);
		var upstream = await ShadowEngine.AskAsync(upstreamPorts, reference, choice.Card, point, clock, cancellationToken).ConfigureAwait(false);
		var server = await ShadowEngine.AskAsync(serverPorts, reference, choice.Card, point, clock, cancellationToken).ConfigureAwait(false);
		var messages = upstream.Failures.Concat(server.Failures).ToList();
		var upstreamView = ShadowView.From(upstream, messages);
		var serverView = ShadowView.From(server, messages);
		return new ShadowComparison
		{
			Id = Guid.NewGuid(),
			RunAtUtc = runAt.UtcDateTime,
			PointId = point.Id,
			Card = choice.Name,
			Class = ShadowClassifier.Classify(upstreamView, serverView).ToString(),
			UpstreamVerdict = upstreamView.Verdict.ToString(),
			ServerVerdict = serverView.Verdict.ToString(),
			UpstreamDetail = upstreamView.Detail,
			ServerDetail = serverView.Detail,
			UpstreamNotes = string.Join('\n', upstreamView.Notes),
			ServerNotes = string.Join('\n', serverView.Notes),
			UpstreamZoneId = upstreamView.ZoneId,
			ServerZoneId = serverView.ZoneId,
			UpstreamTariff = upstreamView.Tariff,
			ServerTariff = serverView.Tariff,
			ServerVerifiedAtUtc = published.OldestVerifiedAtUtc,
		};
	}
	#endregion
}
