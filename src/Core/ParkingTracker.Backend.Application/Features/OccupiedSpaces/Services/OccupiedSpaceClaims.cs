using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Abstractions;
using ParkingTracker.Backend.Application.Features.OccupiedSpaces.Models;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.OccupiedSpaces.Services;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Geo;
using ParkingTracker.Domain.Features.Shared.ValueObjects.Mercator;

namespace ParkingTracker.Backend.Application.Features.OccupiedSpaces.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Decides whether the space of a parked car is shown as occupied and keeps at most one per account (ADR-0054). The link between the
///              account and its claim exists only in the encrypted parking session. A missing consent, a position that is no published space or
///              too many changes never fails the save of the car: the car is stored and its space is not shown.
/// </summary>
public sealed class OccupiedSpaceClaims : IOccupiedSpaceClaims
{
	#region Fields
	/// <summary>
	/// The switch of the feature.
	/// </summary>
	private readonly IOccupiedSpaceSettings settings;

	/// <summary>
	/// The occupied spaces.
	/// </summary>
	private readonly IOccupiedSpaceStore spaces;

	/// <summary>
	/// The parking sessions, which hold the identifiers of the claims.
	/// </summary>
	private readonly ResourceStore<AccountParkingSession> sessions;

	/// <summary>
	/// The preferences, which hold the consent.
	/// </summary>
	private readonly IAccountPreferencesRepository preferences;

	/// <summary>
	/// Lets one request at a time change the space of an account.
	/// </summary>
	private readonly OccupiedSpaceGate gate;

	/// <summary>
	/// Limits how often an account takes another space.
	/// </summary>
	private readonly OccupiedSpaceChangeLimit limit;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="OccupiedSpaceClaims"/> class.
	/// </summary>
	/// <param name="settings">The switch of the feature.</param>
	/// <param name="spaces">The occupied spaces.</param>
	/// <param name="sessions">The parking sessions, which hold the identifiers of the claims.</param>
	/// <param name="preferences">The preferences, which hold the consent.</param>
	/// <param name="gate">Lets one request at a time change the space of an account.</param>
	/// <param name="limit">Limits how often an account takes another space.</param>
	/// <param name="clock">The clock.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public OccupiedSpaceClaims(IOccupiedSpaceSettings settings, IOccupiedSpaceStore spaces, ResourceStore<AccountParkingSession> sessions, IAccountPreferencesRepository preferences, OccupiedSpaceGate gate, OccupiedSpaceChangeLimit limit, TimeProvider clock)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(spaces);
		ArgumentNullException.ThrowIfNull(sessions);
		ArgumentNullException.ThrowIfNull(preferences);
		ArgumentNullException.ThrowIfNull(gate);
		ArgumentNullException.ThrowIfNull(limit);
		ArgumentNullException.ThrowIfNull(clock);
		this.settings = settings;
		this.spaces = spaces;
		this.sessions = sessions;
		this.preferences = preferences;
		this.gate = gate;
		this.limit = limit;
		this.clock = clock;
	}
	#endregion

	#region IOccupiedSpaceClaims Implementation
	/// <inheritdoc />
	public Task<IDisposable> EnterAsync(Guid accountId, CancellationToken cancellationToken) => gate.EnterAsync(accountId, cancellationToken);

	/// <inheritdoc />
	public Task<IDisposable> EnterAsync(Guid firstAccountId, Guid secondAccountId, CancellationToken cancellationToken) => gate.EnterAsync(firstAccountId, secondAccountId, cancellationToken);

	/// <inheritdoc />
	public async Task<Guid?> HoldAsync(UserAccountId accountId, ParkingSessionDocument session, AccountParkingSession? stored, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		ArgumentNullException.ThrowIfNull(session);
		var heldId = ClaimOf(accountId, stored);
		var held = heldId is { } id ? await spaces.FindAsync(id, cancellationToken).ConfigureAwait(false) : null;
		var wanted = await FindSpaceToShowAsync(accountId, session, cancellationToken).ConfigureAwait(false);
		var now = clock.GetUtcNow();
		if (held is not null && wanted == held.Position)
		{
			await spaces.StageAsync(held with { ExpiresAt = OccupiedSpaceRules.ExpiryFrom(now) }, cancellationToken).ConfigureAwait(false);
			return held.Id;
		}

		if (held is not null)
		{
			await spaces.StageRemovalAsync(held.Id, cancellationToken).ConfigureAwait(false);
		}

		if (wanted is not { } position || !limit.TryRecord(accountId.Value, now))
		{
			return null;
		}

		var claim = new OccupiedSpaceClaim(Guid.NewGuid(), position, OccupiedSpaceRules.ExpiryFrom(now));
		await spaces.StageAsync(claim, cancellationToken).ConfigureAwait(false);
		return claim.Id;
	}

	/// <inheritdoc />
	public async Task ReleaseAsync(UserAccountId accountId, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(accountId);
		var stored = await sessions.FindAsync(accountId, cancellationToken).ConfigureAwait(false);
		if (ClaimOf(accountId, stored) is { } held)
		{
			await spaces.StageRemovalAsync(held, cancellationToken).ConfigureAwait(false);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Reads the claim of a stored session. A session that cannot be read gives none: its claim ends by itself after 72 hours.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="stored">The stored session, or <see langword="null"/> for none.</param>
	/// <returns>The identifier of the claim, or <see langword="null"/> when the session holds none.</returns>
	private Guid? ClaimOf(UserAccountId accountId, AccountParkingSession? stored)
	{
		if (stored is null)
		{
			return null;
		}

		var opened = sessions.Open<StoredParkingSession>(accountId, stored);
		return opened.IsSuccess ? opened.Value.ClaimId : null;
	}

	/// <summary>
	/// Finds the published space a session may show.
	/// </summary>
	/// <param name="accountId">The account.</param>
	/// <param name="session">The session being saved.</param>
	/// <param name="cancellationToken">Cancels the reads.</param>
	/// <returns>The space, or <see langword="null"/> when the feature is off, the space was not confirmed, the driver does not consent or the position is no published space.</returns>
	private async Task<MercatorPoint?> FindSpaceToShowAsync(UserAccountId accountId, ParkingSessionDocument session, CancellationToken cancellationToken)
	{
		if (!settings.Enabled || !session.SpaceConfirmed || session.PlaceKind is not null)
		{
			return null;
		}

		var chosen = await preferences.FindByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
		return chosen is { HasCurrentOccupiedSpaceConsent: true }
			? await spaces.FindPublishedSpaceAsync(new GeoPoint(session.Latitude, session.Longitude), cancellationToken).ConfigureAwait(false)
			: null;
	}
	#endregion
}
