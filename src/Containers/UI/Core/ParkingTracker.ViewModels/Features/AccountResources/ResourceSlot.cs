using ParkingTracker.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Application.Features.Accounts.Abstractions;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.ViewModels.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The copy of one account resource that the phone keeps in memory for the life of the process (ADR-0043 section 4): the value, the
///              revision of the server's entity tag it was read at, and the moment the server last confirmed it. Nothing is written to disk. A copy
///              younger than <see cref="ResourceMemory.FreshFor"/> is served as it is; an older one is revalidated with <c>If-None-Match</c>, and when the server cannot
///              be reached the copy in memory is served (the screen says "Offline"), while a value that was never loaded is a failure, never an invented
///              "nothing saved".
/// </summary>
/// <typeparam name="TValue">The value the screens use.</typeparam>
internal sealed class ResourceSlot<TValue>
{
	#region Fields
	/// <summary>
	/// Guards every field.
	/// </summary>
	private readonly Lock gate = new();

	/// <summary>
	/// The revision of the server's copy, or <see langword="null"/> when the server has none.
	/// </summary>
	private long? revision;

	/// <summary>
	/// The value, or <see langword="null"/> when there is none.
	/// </summary>
	private TValue? value;

	/// <summary>
	/// Whether the slot holds an answer, including "none".
	/// </summary>
	private bool isLoaded;

	/// <summary>
	/// The moment the server last confirmed the copy.
	/// </summary>
	private DateTimeOffset confirmedAt;

	/// <summary>
	/// Counts the times the value was forgotten.
	/// </summary>
	private int epoch;
	#endregion

	#region Properties
	/// <summary>
	/// Gets a number that changes each time the value is forgotten, so that work started before can see that it belongs to it no more.
	/// </summary>
	public int Epoch
	{
		get
		{
			lock (gate)
			{
				return epoch;
			}
		}
	}

	/// <summary>
	/// Gets a value indicating whether the slot holds an answer, including "none".
	/// </summary>
	public bool IsLoaded
	{
		get
		{
			lock (gate)
			{
				return isLoaded;
			}
		}
	}

	/// <summary>
	/// Gets the revision of the server's copy, or <see langword="null"/> when the server has none or the slot is empty.
	/// </summary>
	public long? Revision
	{
		get
		{
			lock (gate)
			{
				return revision;
			}
		}
	}

	/// <summary>
	/// Gets the value, or the default when there is none.
	/// </summary>
	public TValue? Value
	{
		get
		{
			lock (gate)
			{
				return value;
			}
		}
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Stores an answer of the server or the result of a write.
	/// </summary>
	/// <param name="newRevision">The revision, or <see langword="null"/> when the server has none.</param>
	/// <param name="newValue">The value, or the default for none.</param>
	/// <param name="at">The moment the server confirmed it.</param>
	public void Set(long? newRevision, TValue? newValue, DateTimeOffset at)
	{
		lock (gate)
		{
			revision = newRevision;
			value = newValue;
			isLoaded = true;
			confirmedAt = at;
		}
	}

	/// <summary>
	/// Records that the server confirmed the copy again (304).
	/// </summary>
	/// <param name="at">The moment.</param>
	public void Confirm(DateTimeOffset at)
	{
		lock (gate)
		{
			confirmedAt = at;
		}
	}

	/// <summary>
	/// Forgets the copy, so that the next read asks the server.
	/// </summary>
	public void Forget()
	{
		lock (gate)
		{
			revision = null;
			value = default;
			isLoaded = false;
			confirmedAt = default;
			epoch++;
		}
	}

	/// <summary>
	/// Tells whether the copy was confirmed recently enough to be served without a request.
	/// </summary>
	/// <param name="now">The moment.</param>
	/// <returns><see langword="true"/> when the slot is loaded and was confirmed less than <see cref="ResourceMemory.FreshFor"/> ago.</returns>
	public bool IsFresh(DateTimeOffset now)
	{
		lock (gate)
		{
			return isLoaded && now - confirmedAt < ResourceMemory.FreshFor;
		}
	}

	/// <summary>
	/// Loads the copy: from memory while it is fresh, otherwise from the server with the entity tag of the copy.
	/// </summary>
	/// <typeparam name="TDocument">The document of the resource.</typeparam>
	/// <param name="read">Reads the resource with the revision the phone holds, or <see langword="null"/>.</param>
	/// <param name="map">Turns the document into the value.</param>
	/// <param name="now">The moment.</param>
	/// <returns>A task with success (read the result from <see cref="Value"/>; <see langword="null"/> means none), also when the server cannot be reached and a copy is held, or the failure when nothing was ever loaded.</returns>
	public async Task<Result> LoadAsync<TDocument>(Func<long?, Task<Result<ResourceRead<TDocument>>>> read, Func<TDocument, TValue> map, DateTimeOffset now)
		where TDocument : class
	{
		ArgumentNullException.ThrowIfNull(read);
		ArgumentNullException.ThrowIfNull(map);
		if (IsFresh(now))
		{
			return Result.Success();
		}

		int asked;
		Result<ResourceRead<TDocument>> answer;
		do
		{
			// An answer to what was asked before the value was forgotten belongs to it no more, so it is asked again.
			asked = Epoch;
			answer = await read(Revision).ConfigureAwait(false);
		}
		while (asked != Epoch);

		if (answer.IsFailure)
		{
			return IsLoaded ? Result.Success() : Result.Failure(answer.Error);
		}

		switch (answer.Value.Outcome)
		{
			case ResourceReadOutcome.Found:
				Set(answer.Value.Revision, map(answer.Value.Document!), now);
				break;
			case ResourceReadOutcome.NotModified when IsLoaded:
				Confirm(now);
				break;
			case ResourceReadOutcome.NotModified:
				return Result.Failure(AccountErrors.Server());
			default:
				Set(null, default, now);
				break;
		}

		return Result.Success();
	}
	#endregion
}
