namespace ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Until when one fuel group and standard step may drive in the Brussels low-emission zone (passenger cars).
/// </summary>
/// <param name="FuelGroup">The fuel group.</param>
/// <param name="Step">The step of the emission standard.</param>
/// <param name="Allowed">Whether the step is allowed at all.</param>
/// <param name="LastAllowedDay">The last day it is allowed, or <see langword="null"/> when no end is set.</param>
public sealed record LowEmissionRule(LowEmissionFuelGroup FuelGroup, LowEmissionStep Step, bool Allowed, DateOnly? LastAllowedDay);
