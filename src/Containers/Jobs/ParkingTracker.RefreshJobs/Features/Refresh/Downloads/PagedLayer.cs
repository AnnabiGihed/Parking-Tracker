using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.RefreshJobs.Features.Refresh.Downloads;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One layer a download reads page by page: how to call it, how big a page is, the address of a page from its start index
///              and size, and how a body becomes rows.
/// </summary>
/// <typeparam name="TRow">The type of the rows the layer gives.</typeparam>
/// <param name="Call">The service, the name of the data and the limit of time of a request.</param>
/// <param name="PageSize">The number of features asked for per page.</param>
/// <param name="Address">Builds the address of a page from its start index and its size.</param>
/// <param name="Parse">Reads the rows of a body.</param>
public sealed record PagedLayer<TRow>(SourceCall Call, int PageSize, Func<int, int, string> Address, Func<string, Result<IReadOnlyList<TRow>>> Parse);
