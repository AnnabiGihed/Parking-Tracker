namespace ParkingTracker.Backend.Application.Features.AccountResources.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : What a write of an account resource is based on (ADR-0043): the resource does not exist yet, or it exists at one named
///              revision. Revision 0 names a resource that does not exist, so the places of an account without a row can be written with
///              <c>If-Match: "0"</c>. A write that finds anything else is refused, so a phone never overwrites what it has not seen.
/// </summary>
/// <param name="ExpectedRevision">The revision the write replaces, 0 for none, or <see langword="null"/> for a create-only write.</param>
public sealed record ResourceWriteCondition(long? ExpectedRevision)
{
	#region Static Instances
	/// <summary>
	/// The condition of a write that creates the resource.
	/// </summary>
	public static readonly ResourceWriteCondition CreateOnly = new((long?)null);
	#endregion

	#region Properties
	/// <summary>
	/// Gets a value indicating whether the write needs the resource to be absent: create-only, or revision 0.
	/// </summary>
	public bool RequiresAbsent => ExpectedRevision is null or 0;
	#endregion

	#region Factory Methods
	/// <summary>
	/// Creates the condition of a write that replaces one revision.
	/// </summary>
	/// <param name="revision">The revision the write replaces; 0 for none.</param>
	/// <returns>The condition.</returns>
	public static ResourceWriteCondition ForRevision(long revision)
	{
		return new ResourceWriteCondition(revision);
	}
	#endregion
}
