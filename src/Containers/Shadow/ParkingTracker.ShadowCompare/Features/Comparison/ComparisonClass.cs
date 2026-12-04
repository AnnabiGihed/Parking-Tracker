namespace ParkingTracker.ShadowCompare.Features.Comparison;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : How two decisions of the same question relate.
/// </summary>
public enum ComparisonClass
{
	/// <summary>
	/// The verdict, zone, tariff, detail and notes all agree.
	/// </summary>
	Same,

	/// <summary>
	/// Only the notes differ: a source moved between the two reads.
	/// </summary>
	Lag,

	/// <summary>
	/// One side could not verify, so the two answers say nothing about each other.
	/// </summary>
	NotComparable,

	/// <summary>
	/// The decisions differ in more than their notes.
	/// </summary>
	Different,
}
