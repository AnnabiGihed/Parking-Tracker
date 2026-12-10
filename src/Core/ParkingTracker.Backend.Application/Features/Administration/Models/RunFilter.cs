using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.RefreshRuns.ValueObjects.Runs;

namespace ParkingTracker.Backend.Application.Features.Administration.Models;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What the list of refresh runs is narrowed to: an area, a status and the period the runs started in. A
///              <see langword="null"/> narrows nothing.
/// </summary>
/// <param name="Area">The area of the runs, or <see langword="null"/> for every area.</param>
/// <param name="Status">The status of the runs, or <see langword="null"/> for every status.</param>
/// <param name="FromUtc">The earliest start, inclusive, or <see langword="null"/>.</param>
/// <param name="ToUtc">The latest start, exclusive, or <see langword="null"/>.</param>
/// <param name="Page">The number of the page, from 1.</param>
/// <param name="PageSize">The most runs a page holds.</param>
public sealed record RunFilter(AreaCode? Area, RunStatus? Status, DateTime? FromUtc, DateTime? ToUtc, int Page, int PageSize);
