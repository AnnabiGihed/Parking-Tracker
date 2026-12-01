using ParkingTracker.Domain.Features.MapLayers.ValueObjects;
using ParkingTracker.ViewModels.Features.Shared;

namespace ParkingTracker.ViewModels.Features.MapLayers;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : What the last successful load of the map layers covered: the padded area, the layers that were active, whether house
///              numbers were fetched, and when. <see cref="LayerRules.IsReloadNeeded"/> compares the next view with it.
/// </summary>
/// <param name="Box">The padded area that was loaded.</param>
/// <param name="Active">The layers that were loaded.</param>
/// <param name="HouseNumbers">Whether house numbers were fetched.</param>
/// <param name="At">When the load finished.</param>
public sealed record LoadedArea(MapBounds Box, LayerSettings Active, bool HouseNumbers, DateTimeOffset At);
