using Microsoft.Extensions.Logging;
using Pivot.Framework.Application.Abstractions;
using Pivot.Framework.Domain.Shared;
using Pivot.Framework.Infrastructure.Abstraction.Outbox.DomainEventPublisher;
using Pivot.Framework.Infrastructure.Persistence.EntityFrameworkCore.UnitOfWork;

namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Shared.Database;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The unit of work of the server context, on Pivot's outbox-backed <see cref="UnitOfWork{TContext}"/> (ADR-0012): one
///              save stamps the audit of the auditable aggregates, turns the domain events the aggregates raised into outbox rows
///              and applies everything in the same transaction. Nothing here drains the outbox; only the Jobs host does.
///              Pivot's failure results carry the text of the database exception, which can hold data of a user, so a refused save
///              is mapped to the two fixed errors of the server (<see cref="ConcurrencyError"/> and <see cref="DatabaseError"/>) and
///              only the code of Pivot's error is logged as a warning, never its message.
/// </summary>
internal sealed partial class ParkingDataUnitOfWork : UnitOfWork<ParkingDataDbContext>
{
	#region Constants
	/// <summary>
	/// The code Pivot gives to a save that lost a race with another change of the same row.
	/// </summary>
	private const string PivotConcurrencyCode = "DbUpdateConcurrencyError";

	/// <summary>
	/// The code Pivot gives to a save the database refused, for example because of a unique index.
	/// </summary>
	private const string PivotDatabaseCode = "DatabaseError";
	#endregion

	#region Static Instances
	/// <summary>
	/// The error of a save that lost a race with another change of the same row.
	/// </summary>
	public static readonly Error ConcurrencyError = new("Persistence.Concurrency", "The data changed while it was being saved.");

	/// <summary>
	/// The error of a save the database refused, for example a unique index.
	/// </summary>
	public static readonly Error DatabaseError = new("Persistence.Database", "The database refused the change.");
	#endregion

	#region Fields
	/// <summary>
	/// The log.
	/// </summary>
	private readonly ILogger<ParkingDataUnitOfWork> logger;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ParkingDataUnitOfWork"/> class.
	/// </summary>
	/// <param name="dbContext">The server database context.</param>
	/// <param name="currentUserProvider">Names the actor the audit of a changed aggregate records; the host provides it.</param>
	/// <param name="domainEventPublisher">Writes the domain events of the saved aggregates to the outbox.</param>
	/// <param name="logger">The log.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ParkingDataUnitOfWork(
		ParkingDataDbContext dbContext,
		ICurrentUserProvider currentUserProvider,
		IDomainEventPublisher<ParkingDataDbContext> domainEventPublisher,
		ILogger<ParkingDataUnitOfWork> logger)
		: base(dbContext, currentUserProvider, domainEventPublisher)
	{
		ArgumentNullException.ThrowIfNull(logger);
		this.logger = logger;
	}
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public override async Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default)
	{
		var result = await base.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
		if (result.IsSuccess)
		{
			return result;
		}

		LogRefused(logger, result.Error.Code);
		return result.Error.Code switch
		{
			PivotConcurrencyCode => Result.Failure(ConcurrencyError, ResultExceptionType.Conflict),
			PivotDatabaseCode => Result.Failure(DatabaseError, ResultExceptionType.Conflict),
			_ => result,
		};
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Writes the log line of a refused save.
	/// </summary>
	/// <param name="logger">The log.</param>
	/// <param name="errorCode">The code of the error Pivot returned, without its message.</param>
	[LoggerMessage(Level = LogLevel.Warning, Message = "A save was refused: {ErrorCode}")]
	private static partial void LogRefused(ILogger logger, string errorCode);
	#endregion
}
