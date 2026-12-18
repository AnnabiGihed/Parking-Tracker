using Microsoft.Extensions.Options;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;

namespace ParkingTracker.ApiService.Features.Authentication.Admin;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The admin allow-list of the API (ADR-0037): the Google subjects of <see cref="AdminOptions"/>, hashed once at start
///              with the same keyed hash the accounts use, so a subject is never compared or kept in the clear after start-up. It
///              answers whether an account is an admin by the hash of its subject. Sign-in and refresh add the admin role to the
///              token only while the account is on the list, and the <c>AdminOnly</c> policy asks the list again on every request,
///              so removing a subject and restarting the API closes the access before the token expires. An empty list makes nobody
///              an admin.
/// </summary>
public sealed class AdminAllowList
{
	#region Fields
	/// <summary>
	/// The hashes of the admin subjects.
	/// </summary>
	private readonly HashSet<SubjectHash> hashes;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="AdminAllowList"/> class.
	/// </summary>
	/// <param name="options">The admin settings.</param>
	/// <param name="hasher">Hashes the subjects.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public AdminAllowList(IOptions<AdminOptions> options, ISubjectHasher hasher)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(hasher);
		hashes = (options.Value.Subjects ?? string.Empty)
			.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
			.Select(subject => SubjectHash.Create(hasher.Hash(subject)))
			.Where(hash => hash.IsSuccess)
			.Select(hash => hash.Value)
			.ToHashSet();
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the number of admins on the list.
	/// </summary>
	public int Count => hashes.Count;
	#endregion

	#region Public Methods
	/// <summary>
	/// Tells whether the account with a subject hash is an admin.
	/// </summary>
	/// <param name="subjectHash">The keyed hash of the Google subject of the account.</param>
	/// <returns><see langword="true"/> when the hash is on the list.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="subjectHash"/> is <see langword="null"/>.</exception>
	public bool Contains(SubjectHash subjectHash)
	{
		ArgumentNullException.ThrowIfNull(subjectHash);
		return hashes.Contains(subjectHash);
	}
	#endregion
}
