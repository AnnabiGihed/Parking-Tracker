using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Abstractions;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Errors;
using ParkingTracker.Backend.Application.Features.PublishedData.Models;
using ParkingTracker.Backend.Application.Features.PublishedData.Services;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Infrastructure.Upstream.Features.PaidHours;
using Pivot.Framework.Application.Abstractions.Messaging.Queries;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.PublishedData.Queries.GetParkingRules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="GetParkingRulesQuery"/>: reads the published rules with their validity texts and keeps those in
///              force at the moment with <see cref="ParkingRuleParser.InForce"/>, the filter the phone applies (ADR-0034); when several
///              rules of a code are in force, the one that started last wins. The tag changes with the minute when the caller names no moment.
/// </summary>
public sealed class GetParkingRulesQueryHandler : IQueryHandler<GetParkingRulesQuery, DataAnswer<ParkingRuleInForce>>
{
	#region Fields
	/// <summary>
	/// Reads the published rows.
	/// </summary>
	private readonly IPublishedDataReader reader;

	/// <summary>
	/// Checks the freshness and builds the answer.
	/// </summary>
	private readonly PublishedDataComposer composer;

	/// <summary>
	/// The clock that gives now.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="GetParkingRulesQueryHandler"/> class.
	/// </summary>
	/// <param name="reader">Reads the published rows.</param>
	/// <param name="composer">Checks the freshness and builds the answer.</param>
	/// <param name="clock">The clock that gives now.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public GetParkingRulesQueryHandler(IPublishedDataReader reader, PublishedDataComposer composer, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(reader);
		ArgumentNullException.ThrowIfNull(composer);
		ArgumentNullException.ThrowIfNull(clock);
		this.reader = reader;
		this.composer = composer;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result<DataAnswer<ParkingRuleInForce>>> Handle(GetParkingRulesQuery request, CancellationToken cancellationToken)
	{
		if (!BrusselsMoment.TryParse(request.At, out var requested))
		{
			return Result.Failure<DataAnswer<ParkingRuleInForce>>(PublishedDataErrors.MomentInvalid, ResultExceptionType.ValidationError);
		}

		var at = BrusselsMoment.Resolve(requested, clock);
		var read = await reader.ReadParkingRulesAsync(new DataQuery(), cancellationToken).ConfigureAwait(false);
		var candidates = read.Rows.Select(entry => new ParkingRuleCandidate(entry.Code, entry.Rule, entry.ActiveFrom, entry.DisabledOn)).ToList();
		var rules = ParkingRuleParser.InForce(candidates, at)
			.Where(rule => request.Code is null || string.Equals(rule.Key, request.Code, StringComparison.Ordinal))
			.OrderBy(rule => rule.Key, StringComparer.Ordinal)
			.Select(rule => new ParkingRuleInForce(rule.Key, rule.Value))
			.ToList();
		var variant = $"code={request.Code}|at={BrusselsMoment.ToTagText(requested, at)}";
		return await composer.ComposeAsync(SourceKind.Rules, read.Sources, rules, variant, at, cancellationToken).ConfigureAwait(false);
	}
	#endregion
}
