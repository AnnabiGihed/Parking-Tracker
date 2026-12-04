namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One page of a list the admin endpoints show, with where it is in the whole list.
/// </summary>
/// <typeparam name="T">The type of the items.</typeparam>
/// <param name="Items">The items of the page, newest first.</param>
/// <param name="Page">The number of the page, from 1.</param>
/// <param name="PageSize">The most items a page holds.</param>
/// <param name="Total">The number of items of the whole list.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);
