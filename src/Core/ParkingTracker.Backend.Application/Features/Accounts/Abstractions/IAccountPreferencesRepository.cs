using ParkingTracker.Domain.Features.Accounts.Aggregates;
using Pivot.Framework.Domain.Repositories;

namespace ParkingTracker.Backend.Application.Features.Accounts.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Port to the preferences of the accounts (ADR-0044). The preferences have the identifier of their account, so
///              <c>FindByIdAsync</c> with the account identifier finds them. Changes are staged and applied when the unit of work
///              saves. Removing preferences is a hard delete.
/// </summary>
public interface IAccountPreferencesRepository : IAsyncCommandRepository<AccountPreferences, UserAccountId>
{
}
