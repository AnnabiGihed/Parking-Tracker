namespace ParkingTracker.Contracts.Features.ReferenceData;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Until when one fuel group and standard step may drive in the Brussels low-emission zone. A reader ignores a row
///              with a value it does not know.
/// </summary>
/// <param name="FuelGroup"><c>Diesel</c> or <c>Petrol</c> (petrol, LPG, CNG, LNG and bioethanol).</param>
/// <param name="Step"><c>Euro1</c> to <c>Euro6</c> (6 a, b, c and 6d-TEMP) or <c>Euro6d</c> (6d and 6e).</param>
/// <param name="Allowed">Whether the step is allowed at all.</param>
/// <param name="LastAllowedDay">The last day the step is allowed; <see langword="null"/> when no end is set.</param>
public sealed record ReferenceLowEmissionRuleResponse(string FuelGroup, string Step, bool Allowed, DateOnly? LastAllowedDay);
