using ParkingTracker.Application.Features.Accounts.Abstractions;
using ParkingTracker.Application.Features.CarSharing.Abstractions;
using ParkingTracker.Application.Features.ClientConfig.Abstractions;
using ParkingTracker.ViewModels.Features.AccountResources;
using ParkingTracker.ViewModels.Features.Shared.Settings;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.CarSharing;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Keeps the side of the shared car in memory for 30 seconds, forgets it when the account leaves, and tells when it changed
///              (ADR-0058).
/// </summary>
public sealed class CarShareStore : ICarShareStore, IDisposable
{
	#region Static Instances
	/// <summary>
	/// How long the answer of the server whether it offers sharing counts as fresh.
	/// </summary>
	public static readonly TimeSpan OfferFreshFor = TimeSpan.FromMinutes(5);
	#endregion

	#region Fields
	/// <summary>
	/// When the client configuration was last read.
	/// </summary>
	private DateTimeOffset offerReadAt;

	/// <summary>
	/// The server.
	/// </summary>
	private readonly ICarShareClient client;

	/// <summary>
	/// Says whether the server offers sharing.
	/// </summary>
	private readonly IClientConfigProvider config;

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly TimeProvider clock;

	/// <summary>
	/// Tells when the data of the account is dropped.
	/// </summary>
	private readonly AccountDataResetNotice resetNotice;

	/// <summary>
	/// Guards the state.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The last status, or <see langword="null"/>.
	/// </summary>
	private CarShareStatus? current;

	/// <summary>
	/// When the status was taken over.
	/// </summary>
	private DateTimeOffset readAt;

	/// <summary>
	/// Counts every change of the state, so that a late answer never replaces a newer one.
	/// </summary>
	private int version;

	/// <summary>
	/// Counts the accounts, so that a late answer of a former one is dropped.
	/// </summary>
	private int account;

	/// <summary>
	/// Whether a lost change was reported that no screen has taken.
	/// </summary>
	private bool dropUnseen;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarShareStore"/> class.
	/// </summary>
	/// <param name="client">The server.</param>
	/// <param name="config">Says whether the server offers sharing.</param>
	/// <param name="clock">The clock.</param>
	/// <param name="resetNotice">Tells when the data of the account is dropped.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarShareStore(ICarShareClient client, IClientConfigProvider config, TimeProvider clock, AccountDataResetNotice resetNotice)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(config);
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(resetNotice);
		this.client = client;
		this.config = config;
		this.clock = clock;
		this.resetNotice = resetNotice;
		resetNotice.DataReset += OnReset;
		config.Changed += OnConfigChanged;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public CarShareStatus? Current
	{
		get
		{
			lock (gate)
			{
				return current;
			}
		}
	}

	/// <inheritdoc />
	public bool IsSharingPossible => config.Current.CarSharing || IsShared;

	/// <inheritdoc />
	public bool IsOfferFresh
	{
		get
		{
			lock (gate)
			{
				return config.IsLoaded && clock.GetUtcNow() - offerReadAt < OfferFreshFor;
			}
		}
	}

	/// <inheritdoc />
	public bool IsShared => Current?.IsShared == true;
	#endregion

	#region Events
	/// <inheritdoc />
	public event EventHandler? Changed;

	/// <inheritdoc />
	public event EventHandler? RoleChanging;

	/// <inheritdoc />
	public event EventHandler? RoleChanged;

	/// <inheritdoc />
	public event EventHandler? ChangeDropped;
	#endregion

	#region ICarShareStore Implementation
	/// <inheritdoc />
	public Task<Result> RefreshAsync(bool force = false, CancellationToken cancellationToken = default)
	{
		return !IsSharingPossible || (!force && IsFresh())
			? Task.FromResult(Result.Success())
			: ReadAsync(cancellationToken);
	}

	/// <inheritdoc />
	public async Task<Result> LearnAsync(CancellationToken cancellationToken = default)
	{
		if (!config.IsLoaded)
		{
			await config.RefreshAsync(cancellationToken).ConfigureAwait(false);
		}

		return !config.IsLoaded && !IsShared
			? Result.Failure(AccountErrors.Network())
			: await RefreshAsync(force: true, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public Task<Result> ConfirmAsync(CancellationToken cancellationToken = default) => ReadAsync(cancellationToken);

	/// <inheritdoc />
	public void Apply(CarShareStatus status)
	{
		ArgumentNullException.ThrowIfNull(status);
		CarShareStatus? former;
		lock (gate)
		{
			former = current;
			current = status;
			readAt = clock.GetUtcNow();
			version++;
		}

		// The first status that is learned is no change of car; what was started while it was not known is handled by the writer
		// (SessionResource drops it for the second person). Between no share and owning, the car stays the same.
		var swapped = former is not null
			&& (former.Role == CarShareRole.Member || status.Role == CarShareRole.Member)
			&& (former.Role != status.Role || !string.Equals(former.ShareKey, status.ShareKey, StringComparison.Ordinal));
		if (swapped)
		{
			RoleChanging?.Invoke(this, EventArgs.Empty);
			RoleChanged?.Invoke(this, EventArgs.Empty);
		}

		if (former != status)
		{
			Changed?.Invoke(this, EventArgs.Empty);
		}
	}

	/// <inheritdoc />
	public void ReportDroppedChange()
	{
		lock (gate)
		{
			dropUnseen = true;
		}

		ChangeDropped?.Invoke(this, EventArgs.Empty);
	}

	/// <inheritdoc />
	public bool TakeDroppedChange()
	{
		lock (gate)
		{
			var taken = dropUnseen;
			dropUnseen = false;
			return taken;
		}
	}
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		resetNotice.DataReset -= OnReset;
		config.Changed -= OnConfigChanged;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Says whether the known status was read a short time ago.
	/// </summary>
	/// <returns>Whether it was.</returns>
	private bool IsFresh()
	{
		lock (gate)
		{
			return current is not null && clock.GetUtcNow() - readAt < ResourceMemory.FreshFor;
		}
	}

	/// <summary>
	/// Reads the status from the server and takes it over, unless a newer one arrived meanwhile.
	/// </summary>
	/// <param name="cancellationToken">Cancels the request.</param>
	/// <returns>A task with the outcome.</returns>
	private async Task<Result> ReadAsync(CancellationToken cancellationToken)
	{
		int startedVersion;
		int startedAccount;
		lock (gate)
		{
			startedVersion = version;
			startedAccount = account;
		}

		var answer = await client.GetAsync(cancellationToken).ConfigureAwait(false);
		lock (gate)
		{
			if (startedAccount != account)
			{
				return Result.Failure(AccountErrors.SessionChanged());
			}

			if (answer.IsSuccess && startedVersion != version)
			{
				return Result.Success();
			}
		}

		if (answer.IsFailure)
		{
			return Result.Failure(answer.Error);
		}

		Apply(answer.Value);
		return Result.Success();
	}

	/// <summary>
	/// Forgets the status of the account that left.
	/// </summary>
	/// <param name="sender">The sender.</param>
	/// <param name="e">No data.</param>
	private void OnReset(object? sender, EventArgs e)
	{
		lock (gate)
		{
			current = null;
			dropUnseen = false;
			readAt = default;
			version++;
			account++;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Notes that the server said what it offers, and passes it on.
	/// </summary>
	/// <param name="sender">The sender.</param>
	/// <param name="e">No data.</param>
	private void OnConfigChanged(object? sender, EventArgs e)
	{
		lock (gate)
		{
			offerReadAt = clock.GetUtcNow();
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}
	#endregion
}
