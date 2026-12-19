using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.Availability.Abstractions;
using ParkingTracker.Application.Features.Availability.Models;
using ParkingTracker.Application.Features.Availability.Services;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.Availability;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The <see cref="IAvailabilityConsent"/> over the preferences endpoint: the server holds the consent and the version of the
///              notice, the phone only remembers the last value it read, in memory. A read that fails counts as "no consent"; a save that fails
///              leaves what the phone knew. Switching off, and a reset of the account data, tell the sender to drop what waits at once. A counter of
///              choices and resets keeps a read that started earlier from overwriting a newer value.
/// </summary>
public sealed class AvailabilityConsentStore : IAvailabilityConsent, IDisposable
{
	#region Fields
	/// <summary>
	/// The preferences endpoint of the account.
	/// </summary>
	private readonly IPreferencesClient preferences;

	/// <summary>
	/// Says when the account data was reset, which happens at a sign-in, a sign-out and a deletion.
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// Guards <see cref="known"/> and <see cref="generation"/>; it is never held across an await.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The last consent read or saved, or <see langword="null"/> when none is known.
	/// </summary>
	private AvailabilityConsentState? known;

	/// <summary>
	/// Counts the choices and the resets, so that a read that started before one of them never overwrites it.
	/// </summary>
	private int generation;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AvailabilityConsentStore"/> class.
	/// </summary>
	/// <param name="preferences">The preferences endpoint of the account.</param>
	/// <param name="resetNotice">Says when the account data was reset.</param>
	public AvailabilityConsentStore(IPreferencesClient preferences, AccountDataResetNotice resetNotice)
	{
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(resetNotice);
		this.preferences = preferences;
		this.resetNotice = resetNotice;
		resetNotice.DataReset += OnReset;
	}
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? Changed;
	#endregion

	#region IAvailabilityConsent Implementation
	/// <inheritdoc />
	public async Task<bool> IsOnAsync(CancellationToken cancellationToken = default)
	{
		lock (gate)
		{
			if (known is { } state)
			{
				return state.IsOn;
			}
		}

		var read = await RefreshAsync(cancellationToken).ConfigureAwait(false);
		return read.IsSuccess && read.Value.IsOn;
	}

	/// <inheritdoc />
	/// <remarks>
	/// A read that was overtaken by a choice or a reset is not stored: it answers with what is known now, or with "no consent" after a reset.
	/// </remarks>
	public async Task<Result<AvailabilityConsentState>> RefreshAsync(CancellationToken cancellationToken = default)
	{
		int asked;
		lock (gate)
		{
			asked = generation;
		}

		var read = await preferences.GetAsync(cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			return Result.Failure<AvailabilityConsentState>(read.Error);
		}

		// A server that does not know the fields leaves them null, which means no consent.
		var state = new AvailabilityConsentState(read.Value.ShareAvailability == true, read.Value.AvailabilityNoticeVersion);
		lock (gate)
		{
			if (generation != asked)
			{
				return known ?? new AvailabilityConsentState(false, null);
			}

			known = state;
		}

		return state;
	}

	/// <inheritdoc />
	/// <remarks>
	/// Switching off takes effect before the save is awaited: the phone stops sending and drops what waits at once. If the save then fails, what
	/// was dropped stays dropped and the phone sends nothing until the next read of the consent; switching on takes effect only after the save.
	/// </remarks>
	public async Task<Result> SetAsync(bool isOn, CancellationToken cancellationToken = default)
	{
		int mine;
		lock (gate)
		{
			mine = ++generation;
			if (!isOn)
			{
				known = new AvailabilityConsentState(false, known?.NoticeVersion);
			}
		}

		if (!isOn)
		{
			Changed?.Invoke(this, EventArgs.Empty);
		}

		var document = new PreferencesDocument(null, ShareAvailability: isOn, AvailabilityNoticeVersion: isOn ? AvailabilityRules.NoticeVersion : null);
		var saved = await preferences.SaveAsync(document, cancellationToken).ConfigureAwait(false);
		if (saved.IsFailure)
		{
			return saved;
		}

		lock (gate)
		{
			if (generation == mine)
			{
				known = new AvailabilityConsentState(isOn, isOn ? AvailabilityRules.NoticeVersion : known?.NoticeVersion);
			}
		}

		if (isOn)
		{
			Changed?.Invoke(this, EventArgs.Empty);
		}

		return Result.Success();
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		resetNotice.DataReset -= OnReset;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Forgets the consent of the account that left and tells the sender to drop what waits.
	/// </summary>
	/// <param name="sender">The notice.</param>
	/// <param name="e">Not used.</param>
	private void OnReset(object? sender, EventArgs e)
	{
		lock (gate)
		{
			generation++;
			known = null;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}
	#endregion
}
