using ParkingTracker.Backend.Application.Features.Accounts.Errors;
using ParkingTracker.Backend.Application.Features.Availability.Abstractions;
using ParkingTracker.Backend.Application.Features.Availability.Errors;
using ParkingTracker.Backend.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.Services;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.PaidHours.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging.Commands;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Features.Availability.Commands.RecordEvent;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Handles <see cref="RecordAvailabilityEventCommand"/> (ADR-0045 sections 3, 4 and 6). It answers success for every event that
///              passes the feature switch, the kind, the consent and the segment, counted or not, so a caller cannot tell a repeat from a
///              count. An event raises a counter at most once per account, segment and kind in 30 minutes, only for an account of at
///              least 7 days and an app that reaches the minimum; the receive time is read once and is never stored.
/// </summary>
public sealed class RecordAvailabilityEventCommandHandler : ICommandHandler<RecordAvailabilityEventCommand>
{
	#region Fields
	/// <summary>
	/// The kill switch and the minimum app version.
	/// </summary>
	private readonly IAvailabilitySettings settings;

	/// <summary>
	/// Reads the consent and the age of the account.
	/// </summary>
	private readonly IAvailabilityAccountReader accounts;

	/// <summary>
	/// Tells whether a segment key is known.
	/// </summary>
	private readonly IAvailabilitySegmentStore segments;

	/// <summary>
	/// Raises the counters and the daily totals.
	/// </summary>
	private readonly IAvailabilityCountStore counts;

	/// <summary>
	/// Gives each driver one voice.
	/// </summary>
	private readonly IContributionLedger ledger;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="RecordAvailabilityEventCommandHandler"/> class.
	/// </summary>
	/// <param name="settings">The kill switch and the minimum app version.</param>
	/// <param name="accounts">Reads the consent and the age of the account.</param>
	/// <param name="segments">Tells whether a segment key is known.</param>
	/// <param name="counts">Raises the counters and the daily totals.</param>
	/// <param name="ledger">Gives each driver one voice.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public RecordAvailabilityEventCommandHandler(
		IAvailabilitySettings settings,
		IAvailabilityAccountReader accounts,
		IAvailabilitySegmentStore segments,
		IAvailabilityCountStore counts,
		IContributionLedger ledger,
		TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(accounts);
		ArgumentNullException.ThrowIfNull(segments);
		ArgumentNullException.ThrowIfNull(counts);
		ArgumentNullException.ThrowIfNull(ledger);
		ArgumentNullException.ThrowIfNull(clock);
		this.settings = settings;
		this.accounts = accounts;
		this.segments = segments;
		this.counts = counts;
		this.ledger = ledger;
		this.clock = clock;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public async Task<Result> Handle(RecordAvailabilityEventCommand request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (!settings.Enabled)
		{
			return Result.Failure(AvailabilityErrors.Disabled, ResultExceptionType.Conflict);
		}

		var kind = ParseKind(request.Kind);
		if (kind is null)
		{
			return Result.Failure(AvailabilityErrors.KindUnsupported, ResultExceptionType.ValidationError);
		}

		var contributor = request.AccountId == Guid.Empty ? null : await accounts.FindContributorAsync(request.AccountId, cancellationToken).ConfigureAwait(false);
		if (contributor is null)
		{
			return Result.Failure(SessionErrors.AccountUnknown, ResultExceptionType.AuthenticationRequired);
		}

		if (!contributor.Shares)
		{
			return Result.Failure(AvailabilityErrors.ConsentMissing, ResultExceptionType.AccessDenied);
		}

		var segment = request.Segment;
		if (string.IsNullOrEmpty(segment) || !await segments.ExistsAsync(segment, cancellationToken).ConfigureAwait(false))
		{
			return Result.Failure(AvailabilityErrors.SegmentUnknown, ResultExceptionType.ValidationError);
		}

		var now = clock.GetUtcNow();
		var counted = Counts(contributor, request, segment, kind.Value, now);
		if (counted)
		{
			// The ledger entry is made before the write and is never released when the write fails or is cancelled: the write may have been
			// committed, and a released entry would let a retry count the same driver twice. A lost count is the safe error.
			await counts.RaiseAsync(segment, kind.Value, AvailabilityBuckets.StartOf(now), cancellationToken).ConfigureAwait(false);
		}

		await counts.AddDailyTotalsAsync(BrusselsTime.At(now).Date, 1, counted ? 1 : 0, 0, cancellationToken).ConfigureAwait(false);
		return Result.Success();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the exact name of a kind; a number or another spelling is refused.
	/// </summary>
	/// <param name="text">The text that was sent.</param>
	/// <returns>The kind, or <see langword="null"/> when the text is not exactly the name of one.</returns>
	private static ContributionKind? ParseKind(string? text)
	{
		return Enum.GetValues<ContributionKind>().Where(kind => string.Equals(kind.ToString(), text, StringComparison.Ordinal)).Select(kind => (ContributionKind?)kind).FirstOrDefault();
	}

	/// <summary>
	/// Decides whether an accepted event counts: the account is old enough, the app is recent enough and the ledger has not heard the same
	/// contribution lately. The ledger is asked last, so an event that cannot count does not use up the voice of the driver.
	/// </summary>
	/// <param name="contributor">The account that sent the event.</param>
	/// <param name="request">The event.</param>
	/// <param name="segment">The key of the segment of the event, already checked.</param>
	/// <param name="kind">The kind of the event.</param>
	/// <param name="now">The receive time, the one reading of the clock that the ledger window and the bucket share.</param>
	/// <returns><see langword="true"/> when the event raises a counter.</returns>
	private bool Counts(AvailabilityContributor contributor, RecordAvailabilityEventCommand request, string segment, ContributionKind kind, DateTimeOffset now)
	{
		var firstCountingDay = contributor.CreatedOn.AddDays(AvailabilityThresholds.MinimumAccountAgeDays);
		if (DateOnly.FromDateTime(now.UtcDateTime) < firstCountingDay)
		{
			return false;
		}

		var appIsRecentEnough = Version.TryParse(request.AppVersion, out var version) && version >= settings.MinimumAppVersion;
		return appIsRecentEnough && ledger.TryRecord(request.AccountId, segment, kind, now);
	}
	#endregion
}
