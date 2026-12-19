using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Domain.Features.Availability.ValueObjects;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;

namespace ParkingTracker.Application.Features.Availability.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Sends the events of ADR-0045 section 2 and keeps them out of the way of everything else. An event starts only when
///              the switches allow it and the place is on a segment, waits a random 30 to 180 seconds, checks the switches again and is
///              sent; it lives in memory for 10 minutes at most and is retried only while the request did not leave the phone. Withdrawing
///              the consent or changing the account drops every event that waits. Nothing is written to disk and nothing is logged.
/// </summary>
public sealed class AvailabilitySender : IAvailabilitySender, IDisposable
{
	#region Fields
	/// <summary>
	/// Tells whether the switches allow an event.
	/// </summary>
	private readonly IAvailabilityEligibility eligibility;

	/// <summary>
	/// Finds the segment of a place.
	/// </summary>
	private readonly ISegmentLookup lookup;

	/// <summary>
	/// Sends the event to the server.
	/// </summary>
	private readonly IAvailabilityEventClient client;

	/// <summary>
	/// Picks the random delay.
	/// </summary>
	private readonly IRandomSource random;

	/// <summary>
	/// The clock of the waits and of the 10-minute limit.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// The consent, whose change drops the events that wait.
	/// </summary>
	private readonly IAvailabilityConsent consent;

	/// <summary>
	/// Guards the cancellation source that all waiting events share.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// Cancelled to drop every event that waits; a new one replaces it afterwards.
	/// </summary>
	private CancellationTokenSource generation = new();
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilitySender"/> class.
	/// </summary>
	/// <param name="eligibility">Tells whether the switches allow an event.</param>
	/// <param name="lookup">Finds the segment of a place.</param>
	/// <param name="client">Sends the event to the server.</param>
	/// <param name="random">Picks the random delay.</param>
	/// <param name="clock">The clock of the waits and of the 10-minute limit.</param>
	/// <param name="consent">The consent, whose change drops the events that wait.</param>
	public AvailabilitySender(IAvailabilityEligibility eligibility, ISegmentLookup lookup, IAvailabilityEventClient client, IRandomSource random, TimeProvider clock, IAvailabilityConsent consent)
	{
		ArgumentNullException.ThrowIfNull(eligibility);
		ArgumentNullException.ThrowIfNull(lookup);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(random);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(consent);
		this.eligibility = eligibility;
		this.lookup = lookup;
		this.client = client;
		this.random = random;
		this.clock = clock;
		this.consent = consent;
		consent.Changed += OnConsentChanged;
	}
	#endregion

	#region IAvailabilitySender Implementation
	/// <inheritdoc />
	public Task ReportStopConfirmedAsync(GeoPoint place, double? accuracyMetres)
	{
		return accuracyMetres is { } accuracy && IsAccurate(accuracy) ? ShareAsync(ContributionKind.Parked, place, accuracy) : Task.CompletedTask;
	}

	/// <inheritdoc />
	public Task ReportSavedByHandAsync(GeoPoint place, double accuracyMetres, DateTimeOffset fixReceivedAt)
	{
		var isFresh = clock.GetUtcNow() - fixReceivedAt < AvailabilityRules.FreshFixLimit;
		return isFresh && IsAccurate(accuracyMetres) ? ShareAsync(ContributionKind.Parked, place, accuracyMetres) : Task.CompletedTask;
	}

	/// <inheritdoc />
	public Task ReportLeftAsync(GeoPoint parkedPlace, double? accuracyMetres)
	{
		// A car saved at a pin or at a poor fix may stand in another street, so its departure is not shared (ADR-0045, section 2).
		return accuracyMetres is { } accuracy && IsAccurate(accuracy) ? ShareAsync(ContributionKind.Left, parkedPlace, accuracy) : Task.CompletedTask;
	}

	/// <inheritdoc />
	public void DropAll()
	{
		CancellationTokenSource dropped;
		lock (gate)
		{
			dropped = generation;
			generation = new CancellationTokenSource();
		}

		dropped.Cancel();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		consent.Changed -= OnConsentChanged;
		DropAll();
		lock (gate)
		{
			generation.Dispose();
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a fix is accurate enough to start an event; an accuracy of zero or less means the device gave none.
	/// </summary>
	/// <param name="accuracyMetres">The accuracy in metres.</param>
	/// <returns><see langword="true"/> when the fix is accurate to 20 metres or better.</returns>
	private static bool IsAccurate(double accuracyMetres) => accuracyMetres is > 0 and <= AvailabilityRules.MaximumAccuracyMetres;

	/// <summary>
	/// Drops what waits when the consent or the account changed.
	/// </summary>
	/// <param name="sender">The consent.</param>
	/// <param name="e">Not used.</param>
	private void OnConsentChanged(object? sender, EventArgs e) => DropAll();

	/// <summary>
	/// Gets the token that a call to <see cref="DropAll"/> cancels.
	/// </summary>
	/// <returns>The token of the events that wait now.</returns>
	private CancellationToken CurrentToken()
	{
		lock (gate)
		{
			return generation.Token;
		}
	}

	/// <summary>
	/// Runs one event from the first check to the end. Whatever goes wrong ends the event: sharing is never worth a failure elsewhere.
	/// </summary>
	/// <param name="kind">Whether the car parked or left.</param>
	/// <param name="place">The place, which is used for the lookup of the segment and then forgotten.</param>
	/// <param name="accuracyMetres">The accuracy of the place.</param>
	/// <returns>A task that ends when the event was sent or dropped.</returns>
	private async Task ShareAsync(ContributionKind kind, GeoPoint place, double accuracyMetres)
	{
		try
		{
			var token = CurrentToken();
			var deadline = clock.GetUtcNow() + AvailabilityRules.HoldLimit;
			if (!await eligibility.IsAllowedAsync(token).ConfigureAwait(false))
			{
				return;
			}

			var segment = await lookup.FindAsync(place, accuracyMetres, token).ConfigureAwait(false);
			if (segment is null)
			{
				return;
			}

			var delay = TimeSpan.FromSeconds(random.Between(AvailabilityRules.MinimumDelaySeconds, AvailabilityRules.MaximumDelaySeconds + 1));
			await Task.Delay(delay, clock, token).ConfigureAwait(false);

			// The driver may have withdrawn the consent or left the account while the event waited.
			if (await eligibility.IsAllowedAsync(token).ConfigureAwait(false))
			{
				await SendAsync(kind, segment, deadline, token).ConfigureAwait(false);
			}
		}
		catch (OperationCanceledException)
		{
			// The event was dropped on purpose.
		}
#pragma warning disable CA1031 // Sharing is optional: any other fault only drops the event and must not reach the detection.
		catch (Exception)
#pragma warning restore CA1031
		{
			// Nothing is logged: the segment and the place must not reach a log.
		}
	}

	/// <summary>
	/// Sends the event, and again only while the request did not leave the phone and the 10 minutes last.
	/// </summary>
	/// <param name="kind">Whether the car parked or left.</param>
	/// <param name="segment">The key of the segment.</param>
	/// <param name="deadline">When the event is dropped.</param>
	/// <param name="token">Drops the event.</param>
	/// <returns>A task that ends when the event was sent or dropped.</returns>
	private async Task SendAsync(ContributionKind kind, string segment, DateTimeOffset deadline, CancellationToken token)
	{
		while (clock.GetUtcNow() < deadline)
		{
			var outcome = await client.PostEventAsync(kind, segment, token).ConfigureAwait(false);
			if (outcome != AvailabilityPostOutcome.NotReached)
			{
				return;
			}

			await Task.Delay(TimeSpan.FromSeconds(AvailabilityRules.RetrySeconds), clock, token).ConfigureAwait(false);
		}
	}
	#endregion
}
