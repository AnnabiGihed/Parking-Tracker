using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Areas;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.FreshnessChecks;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Publication;
using ParkingTracker.Domain.Features.CoverageAreas.ValueObjects.Refresh;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Domain.Features.CoverageAreas.Errors;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The errors of the coverage area, its published datasets and the value objects of the parking data context; each code
///              is stable and dotted. The two guard codes are the <see cref="FailureCode.GuardRejected"/> code the clients know.
/// </summary>
public static class CoverageAreaErrors
{
	#region Static Instances
	/// <summary>
	/// The area code is not a lower-case slug.
	/// </summary>
	public static readonly Error AreaCodeInvalid = new("CoverageArea.Code.Invalid", "An area code is a lower-case slug of letters, digits and single hyphens, 40 characters at most.");

	/// <summary>
	/// The area code and the area kind disagree: only the region area has the code <c>region</c>.
	/// </summary>
	public static readonly Error AreaCodeDoesNotMatchKind = new("CoverageArea.Code.KindMismatch", "Only the region area has the code 'region'.");

	/// <summary>
	/// The failure code is not a dotted code of capitalised segments.
	/// </summary>
	public static readonly Error FailureCodeInvalid = new("CoverageArea.FailureCode.Invalid", "A failure code has two or more dotted segments that start with a capital letter, 100 characters at most.");

	/// <summary>
	/// The content hash is not 64 lowercase hexadecimal characters.
	/// </summary>
	public static readonly Error ContentHashInvalid = new("CoverageArea.ContentHash.Invalid", "A content hash is 64 lowercase hexadecimal characters.");

	/// <summary>
	/// The cron expression of a schedule does not have five or six fields of cron characters.
	/// </summary>
	public static readonly Error ScheduleCronInvalid = new("CoverageArea.Schedule.CronInvalid", "A schedule is a cron expression of five or six fields.");

	/// <summary>
	/// The maximum drop of a publication guard is outside 0 to 100 percent.
	/// </summary>
	public static readonly Error GuardDropInvalid = new("CoverageArea.Guard.DropInvalid", "The maximum drop of a publication guard is between 0 and 100 percent.");

	/// <summary>
	/// The candidate dataset has no rows; an empty upstream answer would erase the area.
	/// </summary>
	public static readonly Error GuardNoRows = new(FailureCode.GuardRejectedValue, "The dataset has no rows.");

	/// <summary>
	/// The freshness policy lacks a source or has a maximum age that is not positive.
	/// </summary>
	public static readonly Error FreshnessPolicyInvalid = new("CoverageArea.FreshnessPolicy.Invalid", "A freshness policy has a positive maximum age for every source.");

	/// <summary>
	/// The row count of a dataset is negative.
	/// </summary>
	public static readonly Error RowCountInvalid = new("CoverageArea.Dataset.RowCountInvalid", "A row count is zero or more.");

	/// <summary>
	/// The verification moment is earlier than the one already recorded; it only moves forward.
	/// </summary>
	public static readonly Error VerificationMovedBack = new("CoverageArea.Dataset.VerificationMovedBack", "A dataset's verification moment only moves forward.");

	/// <summary>
	/// The area has no published dataset of the source.
	/// </summary>
	public static readonly Error DatasetNotFound = new("CoverageArea.Dataset.NotFound", "The area has no published dataset of this source.");

	/// <summary>
	/// The national (NIS) code is not one of the 19 municipalities of the region.
	/// </summary>
	public static readonly Error NationalCodeUnknown = new("CoverageArea.Code.NationalCodeUnknown", "The national code is not one of the 19 municipalities of the Brussels-Capital Region.");
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates the error of a candidate dataset that dropped more rows than the guard allows.
	/// </summary>
	/// <param name="publishedRowCount">The row count of the published dataset.</param>
	/// <param name="candidateRowCount">The row count of the candidate.</param>
	/// <param name="maximumDropPercent">The largest drop the guard accepts, in percent.</param>
	/// <returns>An error with the <see cref="FailureCode.GuardRejected"/> code.</returns>
	public static Error GuardDropTooLarge(int publishedRowCount, int candidateRowCount, int maximumDropPercent)
	{
		return new Error(
			FailureCode.GuardRejectedValue,
			$"The dataset dropped from {publishedRowCount} to {candidateRowCount} rows, more than {maximumDropPercent} %.");
	}

	/// <summary>
	/// Creates the error of a source that the kind of the area does not serve.
	/// </summary>
	/// <param name="source">The source.</param>
	/// <param name="kind">The kind of the area.</param>
	/// <returns>The error.</returns>
	public static Error SourceNotServed(SourceKind source, AreaKind kind)
	{
		return new Error("CoverageArea.Source.NotServed", $"A {kind} area has no {source} dataset.");
	}

	/// <summary>
	/// Creates the error of a refresh job that the area does not run.
	/// </summary>
	/// <param name="job">The job.</param>
	/// <param name="code">The code of the area.</param>
	/// <returns>The error.</returns>
	public static Error JobNotServed(RefreshJob job, AreaCode code)
	{
		return new Error("CoverageArea.Job.NotServed", $"The area '{code}' has no {job} job.");
	}
	#endregion
}
