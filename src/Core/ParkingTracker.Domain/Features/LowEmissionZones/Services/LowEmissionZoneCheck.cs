using ParkingTracker.Domain.Features.Vehicles.ValueObjects;
using ParkingTracker.Domain.Features.LowEmissionZones.ValueObjects;

namespace ParkingTracker.Domain.Features.LowEmissionZones.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Tells whether a passenger car may drive in the Brussels low-emission zone on a day. The app knows less than the rules
///              need (no Euro 6 variant, no fuel of a hybrid), so it decides over every candidate the vehicle can be and answers only
///              what all of them agree on. It does no I/O: the rules and the day, a Brussels day, are passed in.
/// </summary>
public static class LowEmissionZoneCheck
{
	#region Public Methods
	/// <summary>
	/// Decides what can be said about a vehicle.
	/// </summary>
	/// <param name="fuel">What the vehicle runs on; electric and hydrogen are allowed without rules and without a standard.</param>
	/// <param name="euroNorm">The emission standard of the vehicle.</param>
	/// <param name="rules">The published rules, or <see langword="null"/> when they are not available.</param>
	/// <param name="today">The day in Brussels.</param>
	/// <returns>
	/// Allowed with the earliest last day of the candidates when all are allowed, not allowed when none is, depends when they
	/// differ, and cannot tell when the standard is unknown or a candidate has no rule.
	/// </returns>
	public static LowEmissionAccess Decide(FuelType fuel, EuroNorm euroNorm, LowEmissionRules? rules, DateOnly today)
	{
		if (fuel is FuelType.Electric or FuelType.Hydrogen)
		{
			return new LowEmissionAccess(LowEmissionOutcome.Allowed, null, rules?.ReadOn);
		}

		var cannotTell = new LowEmissionAccess(LowEmissionOutcome.CannotTell, null, rules?.ReadOn);
		var steps = StepsOf(euroNorm);
		var groups = GroupsOf(fuel);
		if (rules is null || steps.Length == 0 || groups.Length == 0)
		{
			return cannotTell;
		}

		var candidates = new List<LowEmissionRule>();
		foreach (var group in groups)
		{
			foreach (var step in steps)
			{
				var rule = rules.Rules.FirstOrDefault(listed => listed.FuelGroup == group && listed.Step == step);
				if (rule is null)
				{
					return cannotTell;
				}

				candidates.Add(rule);
			}
		}

		var allowed = candidates.Count(rule => IsAllowedOn(rule, today));
		if (allowed == 0)
		{
			return new LowEmissionAccess(LowEmissionOutcome.NotAllowed, null, rules.ReadOn);
		}

		return allowed == candidates.Count
			? new LowEmissionAccess(LowEmissionOutcome.Allowed, candidates.Min(rule => rule.LastAllowedDay), rules.ReadOn)
			: new LowEmissionAccess(LowEmissionOutcome.Depends, null, rules.ReadOn);
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Tells whether a rule allows driving on a day.
	/// </summary>
	/// <param name="rule">The rule.</param>
	/// <param name="day">The day.</param>
	/// <returns><see langword="true"/> up to and including the last allowed day.</returns>
	private static bool IsAllowedOn(LowEmissionRule rule, DateOnly day) => rule.Allowed && (rule.LastAllowedDay is not { } last || day <= last);

	/// <summary>
	/// Lists the steps a standard can be.
	/// </summary>
	/// <param name="euroNorm">The standard.</param>
	/// <returns>The steps; none for an unknown standard.</returns>
	private static LowEmissionStep[] StepsOf(EuroNorm euroNorm)
	{
		return euroNorm switch
		{
			EuroNorm.Euro1 => [LowEmissionStep.Euro1],
			EuroNorm.Euro2 => [LowEmissionStep.Euro2],
			EuroNorm.Euro3 => [LowEmissionStep.Euro3],
			EuroNorm.Euro4 => [LowEmissionStep.Euro4],
			EuroNorm.Euro5 => [LowEmissionStep.Euro5],
			EuroNorm.Euro6 => [LowEmissionStep.Euro6, LowEmissionStep.Euro6d],
			_ => [],
		};
	}

	/// <summary>
	/// Lists the fuel groups a vehicle can be in.
	/// </summary>
	/// <param name="fuel">What the vehicle runs on.</param>
	/// <returns>The groups; both for a hybrid, whose engine fuel the app does not ask.</returns>
	private static LowEmissionFuelGroup[] GroupsOf(FuelType fuel)
	{
		return fuel switch
		{
			FuelType.Diesel => [LowEmissionFuelGroup.Diesel],
			FuelType.Petrol or FuelType.Gas or FuelType.FlexFuel => [LowEmissionFuelGroup.Petrol],
			FuelType.Hybrid or FuelType.PlugInHybrid => [LowEmissionFuelGroup.Diesel, LowEmissionFuelGroup.Petrol],
			_ => [],
		};
	}
	#endregion
}
