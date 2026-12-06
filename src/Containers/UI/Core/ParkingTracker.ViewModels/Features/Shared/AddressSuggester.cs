using ParkingTracker.Application.Features.AddressSearch.Queries.SuggestAddresses;
using ParkingTracker.Domain.Features.AddressSearch.ValueObjects;
using Pivot.Framework.Application.Abstractions.Messaging;

namespace ParkingTracker.ViewModels.Features.Shared;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The type-ahead of an address box (ADR-0041): a text of at least three characters, still unchanged after 300 ms, asks
///              the Application for suggestions; a newer text, a submit or a pick cancels the timer and the request in flight, and an
///              answer that arrives after that is dropped. A failed or empty request says nothing, because the suggestions are a
///              convenience and a submitted search still works.
/// </summary>
internal sealed class AddressSuggester : IDisposable
{
	#region Constants
	/// <summary>
	/// The fewest characters, after trimming, that start a suggestion request.
	/// </summary>
	internal const int MinimumLength = SuggestAddressesQueryValidator.MinLength;

	/// <summary>
	/// How long the text must stay unchanged before a request is sent.
	/// </summary>
	internal static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);
	#endregion

	#region Fields
	/// <summary>
	/// Sends the request to the Application.
	/// </summary>
	private readonly ISender sender;

	/// <summary>
	/// Creates the debounce timer.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Receives the suggestions of the last text when there is at least one.
	/// </summary>
	private readonly Action<IReadOnlyList<AddressMatch>> onSuggestions;

	/// <summary>
	/// Guards <see cref="timer"/>, <see cref="cancellation"/>, <see cref="generation"/> and <see cref="isDisposed"/>; an answer is
	/// delivered while it is held, so that a cancel cannot land between the check of the generation and the delivery.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The timer that waits for the text to stand still.
	/// </summary>
	private ITimer? timer;

	/// <summary>
	/// Cancels the request in flight.
	/// </summary>
	private CancellationTokenSource? cancellation;

	/// <summary>
	/// Counts the texts and cancellations, so that an answer of an older one is recognised and dropped.
	/// </summary>
	private long generation;

	/// <summary>
	/// Whether the suggester was disposed; it then arms no timer and delivers nothing.
	/// </summary>
	private bool isDisposed;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AddressSuggester"/> class.
	/// </summary>
	/// <param name="sender">Sends the request to the Application.</param>
	/// <param name="clock">Creates the debounce timer.</param>
	/// <param name="onSuggestions">Receives the suggestions of the last text when there is at least one.</param>
	internal AddressSuggester(ISender sender, TimeProvider clock, Action<IReadOnlyList<AddressMatch>> onSuggestions)
	{
		ArgumentNullException.ThrowIfNull(sender);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(onSuggestions);
		this.sender = sender;
		this.clock = clock;
		this.onSuggestions = onSuggestions;
	}
	#endregion

	#region Internal Methods
	/// <summary>
	/// Handles a new text: cancels what was waiting and, for a text of at least three characters, waits 300 ms before asking.
	/// </summary>
	/// <param name="text">What the user typed so far.</param>
	internal void TextChanged(string? text)
	{
		var typed = text?.Trim() ?? string.Empty;
		long current;
		lock (gate)
		{
			CancelLocked();
			if (isDisposed || typed.Length < MinimumLength)
			{
				return;
			}

			current = generation;
			timer = clock.CreateTimer(_ => StartRequest(typed, current), null, Debounce, Timeout.InfiniteTimeSpan);
		}
	}

	/// <summary>
	/// Cancels the timer and the request in flight, so that nothing arrives later, for a submit, a pick or a text that is too short.
	/// </summary>
	internal void Cancel()
	{
		lock (gate)
		{
			CancelLocked();
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		lock (gate)
		{
			isDisposed = true;
			CancelLocked();
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Drops the timer and the request of the previous text; the caller holds <see cref="gate"/>.
	/// </summary>
	private void CancelLocked()
	{
		generation++;
		timer?.Dispose();
		timer = null;
		cancellation?.Cancel();
		cancellation?.Dispose();
		cancellation = null;
	}

	/// <summary>
	/// Starts the request of the timer without waiting for it, because the timer callback cannot await; <see cref="RequestAndDeliverAsync"/> keeps every failure of the request inside.
	/// </summary>
	/// <param name="typed">The trimmed text.</param>
	/// <param name="forGeneration">The generation of the text that started the timer.</param>
	private void StartRequest(string typed, long forGeneration)
	{
		_ = RequestAndDeliverAsync(typed, forGeneration);
	}

	/// <summary>
	/// Asks for the suggestions of a text and hands them on unless a newer text, a submit, a pick or a disposal came meanwhile. The
	/// check and the delivery share one lock, so that a stale answer can never be applied.
	/// </summary>
	/// <param name="typed">The trimmed text.</param>
	/// <param name="forGeneration">The generation of the text that started the timer.</param>
	/// <returns>A task that completes when the answer was handed on or dropped.</returns>
	private async Task RequestAndDeliverAsync(string typed, long forGeneration)
	{
		CancellationToken token;
		lock (gate)
		{
			if (isDisposed || forGeneration != generation)
			{
				return;
			}

			cancellation = new CancellationTokenSource();
			token = cancellation.Token;
		}

		var matches = await RequestAsync(typed, token).ConfigureAwait(false);
		if (matches is null)
		{
			return;
		}

		// Outside the try of the request on purpose: a failure of the screen is a bug to see, not a failed suggestion.
		lock (gate)
		{
			if (!isDisposed && forGeneration == generation)
			{
				onSuggestions(matches);
			}
		}
	}

	/// <summary>
	/// Sends the request; a failed, cancelled or empty request gives nothing.
	/// </summary>
	/// <param name="typed">The trimmed text.</param>
	/// <param name="token">Cancels the request.</param>
	/// <returns>The suggestions, or <see langword="null"/> when there are none to show.</returns>
	private async Task<IReadOnlyList<AddressMatch>?> RequestAsync(string typed, CancellationToken token)
	{
		try
		{
			var result = await sender.Send(new SuggestAddressesQuery(typed), token).ConfigureAwait(false);
			return result.IsFailure || result.Value.Matches.Count == 0 ? null : result.Value.Matches;
		}
#pragma warning disable CA1031 // Fire-and-forget on a timer: an unobserved failure would be lost anyway, and the suggestions are optional.
		catch (Exception)
		{
			// A cancelled or broken request leaves the screen as it is; a submitted search still works.
			return null;
		}
#pragma warning restore CA1031
	}
	#endregion
}
