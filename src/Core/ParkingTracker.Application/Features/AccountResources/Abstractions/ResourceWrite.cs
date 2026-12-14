namespace ParkingTracker.Application.Features.AccountResources.Abstractions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The answer of a write of an account resource: the outcome, the new revision when it was saved, the HTTP status of a refusal and
///              the id the server created for a new favourite.
/// </summary>
/// <param name="Outcome">What the server answered.</param>
/// <param name="Revision">The new revision when the write was saved; otherwise 0.</param>
/// <param name="Status">The HTTP status of a refusal; otherwise 0.</param>
/// <param name="CreatedId">The id of the favourite the server created, or <see langword="null"/>.</param>
public sealed record ResourceWrite(ResourceWriteOutcome Outcome, long Revision, int Status, Guid? CreatedId = null)
{
	#region Static Instances
	/// <summary>
	/// The condition of the write did not hold.
	/// </summary>
	public static readonly ResourceWrite Stale = new(ResourceWriteOutcome.Stale, 0, 412);

	/// <summary>
	/// The profile document was split into the resources of the account.
	/// </summary>
	public static readonly ResourceWrite Moved = new(ResourceWriteOutcome.Moved, 0, 409);
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the server stored the change.
	/// </summary>
	public bool IsSaved => Outcome == ResourceWriteOutcome.Saved;
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the answer for a stored change.
	/// </summary>
	/// <param name="revision">The new revision.</param>
	/// <param name="createdId">The id the server created, if any.</param>
	/// <returns>The answer.</returns>
	public static ResourceWrite Saved(long revision, Guid? createdId = null) => new(ResourceWriteOutcome.Saved, revision, 0, createdId);

	/// <summary>
	/// Builds the answer for a refusal that a retry does not fix.
	/// </summary>
	/// <param name="status">The HTTP status.</param>
	/// <returns>The answer.</returns>
	public static ResourceWrite Rejected(int status) => new(ResourceWriteOutcome.Rejected, 0, status);
	#endregion
}
