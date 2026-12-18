namespace ParkingTracker.Contracts.Features.ParkingData.ParkingRules;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The parking rule of one zone code that is in force at the moment asked for.
/// </summary>
/// <param name="Code">The zone code.</param>
/// <param name="ZoneType">Free, Payable, Derogation, Disk, Residents or Reserved; <see langword="null"/> when upstream gave none.</param>
/// <param name="Name">The name of the rule, or <see langword="null"/>.</param>
/// <param name="PaidDays">The days of the week the rule is paid, Monday first.</param>
/// <param name="StartHour">The hour the paid period starts, or <see langword="null"/>.</param>
/// <param name="EndHour">The hour the paid period ends, or <see langword="null"/>.</param>
/// <param name="PaidOnHolidays">Whether public holidays are paid.</param>
/// <param name="Charge60">The charge for one hour, or <see langword="null"/>.</param>
/// <param name="FreeTime">The free minutes, or <see langword="null"/>.</param>
/// <param name="MaxTime">The most minutes one may park, or <see langword="null"/>.</param>
/// <param name="Fee">The fee, or <see langword="null"/>.</param>
public sealed record ParkingRuleResponse(string Code, string? ZoneType, string? Name, IReadOnlyList<string> PaidDays, string? StartHour, string? EndHour, bool PaidOnHolidays, decimal? Charge60, int? FreeTime, int? MaxTime, decimal? Fee);
