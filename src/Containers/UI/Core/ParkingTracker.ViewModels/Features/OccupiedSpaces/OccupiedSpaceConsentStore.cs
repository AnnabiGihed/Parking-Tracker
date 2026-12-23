using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Contracts.Features.Accounts;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.OccupiedSpaces;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps the consent to show the exact space of the parked car (ADR-0054) in the preferences of the account and its last value in
///              memory. The value is known only from an answer of the server, so the switch never shows "off" while others may still see the
///              car. A read that started before a choice or an account change never overwrites it.
/// </summary>
public sealed class OccupiedSpaceConsentStore : IOccupiedSpaceConsent, IDisposable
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
	/// The last value the server confirmed, or <see langword="null"/> when none is known.
	/// </summary>
	private bool? known;

	/// <summary>
	/// Counts the choices and the resets, so that an older answer is recognised.
	/// </summary>
	private int generation;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceConsentStore"/> class.
	/// </summary>
	/// <param name="preferences">The preferences endpoint of the account.</param>
	/// <param name="resetNotice">Says when the account data was reset.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public OccupiedSpaceConsentStore(IPreferencesClient preferences, AccountDataResetNotice resetNotice)
	{
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(resetNotice);
		this.preferences = preferences;
		this.resetNotice = resetNotice;
		resetNotice.DataReset += OnReset;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public bool? IsOn
	{
		get
		{
			lock (gate)
			{
				return known;
			}
		}
	}
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? Changed;
	#endregion

	#region IOccupiedSpaceConsent Implementation
	/// <inheritdoc />
	public async Task<Result> RefreshAsync(CancellationToken cancellationToken = default)
	{
		int asked;
		lock (gate)
		{
			asked = generation;
		}

		var read = await preferences.GetAsync(cancellationToken).ConfigureAwait(false);
		if (read.IsFailure)
		{
			return Result.Failure(read.Error);
		}

		// A server that does not know the field leaves it null, which means no consent.
		Remember(asked, read.Value.ShareOccupiedSpace == true);
		return Result.Success();
	}

	/// <inheritdoc />
	public Task<Result> GiveAsync(CancellationToken cancellationToken = default)
	{
		return SaveAsync(new PreferencesDocument(null, ShareOccupiedSpace: true, OccupiedSpaceNoticeVersion: OccupiedSpaceRules.NoticeVersion), cancellationToken);
	}

	/// <inheritdoc />
	public Task<Result> WithdrawAsync(CancellationToken cancellationToken = default)
	{
		// Sent even when the phone believes it is off: another phone of the account may have switched it on.
		return SaveAsync(new PreferencesDocument(null, ShareOccupiedSpace: false), cancellationToken);
	}
	#endregion

	#region IDisposable Implementation
	/// <summary>
	/// Stops listening to the notice of an account change.
	/// </summary>
	public void Dispose()
	{
		resetNotice.DataReset -= OnReset;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Saves a choice and keeps it once the server has stored it. After a failed save that gave the consent it is unknown whether the server
	/// stored it, because the answer can be lost.
	/// </summary>
	/// <param name="choice">The document that holds only the choice.</param>
	/// <param name="cancellationToken">Cancels the call.</param>
	/// <returns>A task with the outcome of the call.</returns>
	private async Task<Result> SaveAsync(PreferencesDocument choice, CancellationToken cancellationToken)
	{
		int mine;
		lock (gate)
		{
			mine = ++generation;
		}

		var saved = await preferences.SaveAsync(choice, cancellationToken).ConfigureAwait(false);
		if (saved.IsSuccess)
		{
			Remember(mine, choice.ShareOccupiedSpace == true);
		}
		else if (choice.ShareOccupiedSpace == true && IsOn != true)
		{
			Remember(mine, null);
		}

		return saved;
	}

	/// <summary>
	/// Keeps what is known of the consent, unless a later choice or an account change overtook it.
	/// </summary>
	/// <param name="asked">The generation at the start of the call.</param>
	/// <param name="value">The value the server confirmed, or <see langword="null"/> when it is unknown.</param>
	private void Remember(int asked, bool? value)
	{
		lock (gate)
		{
			if (generation != asked)
			{
				return;
			}

			known = value;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Forgets the consent of the account that left.
	/// </summary>
	/// <param name="sender">The notice.</param>
	/// <param name="e">No data.</param>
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
