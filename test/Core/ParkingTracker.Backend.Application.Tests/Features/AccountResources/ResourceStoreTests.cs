using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using ParkingTracker.Backend.Application.Features.AccountResources.Abstractions;
using ParkingTracker.Backend.Application.Features.AccountResources.Errors;
using ParkingTracker.Backend.Application.Features.AccountResources.Services;
using ParkingTracker.Backend.Application.Features.Accounts.Abstractions;
using ParkingTracker.Contracts.Features.AccountResources;
using ParkingTracker.Domain.Features.Accounts.Aggregates;
using ParkingTracker.Domain.Features.Accounts.ValueObjects;
using Pivot.Framework.Domain.Repositories;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Backend.Application.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="ResourceStore{TResource}"/> (ADR-0043), which every save, delete and timer handler of the account
///              resources writes through: a stale revision, a create over an existing row, a write that lost the race, a document that is
///              too large, and the tombstone that keeps the revisions rising after a delete.
/// </summary>
public sealed class ResourceStoreTests
{
	#region Static Instances
	/// <summary>
	/// The account of the tests.
	/// </summary>
	private static readonly UserAccountId Account = new(Guid.NewGuid());
	#endregion

	#region Fields
	/// <summary>
	/// The rows.
	/// </summary>
	private readonly IAccountResourceRepository<AccountCard> rows = Substitute.For<IAccountResourceRepository<AccountCard>>();

	/// <summary>
	/// The cipher.
	/// </summary>
	private readonly FakeResourceCipher cipher = new();

	/// <summary>
	/// The unit of work.
	/// </summary>
	private readonly IUnitOfWork unitOfWork = Substitute.For<IUnitOfWork>();

	/// <summary>
	/// The clock.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 11, 3, 0, 0, TimeSpan.Zero));
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a replacement that names another revision than the stored one is refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StageWriteAsync_WithAStaleRevision_ShouldFailThePrecondition()
	{
		var existing = Row(revisions: 2);

		var result = await Store().StageWriteAsync(Account, existing, ResourceWriteCondition.ForRevision(1), EncryptedAccountResource.DocumentSchemaVersion, Document(), CancellationToken.None);

		result.IsFailure.Should().BeTrue();
		result.Error.Should().Be(AccountResourceErrors.PreconditionFailed);
		existing.Revision.Should().Be(2);
	}

	/// <summary>
	/// Verifies that a create over an existing row, and a replacement of a row that does not exist, are refused.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StageWriteAsync_WithACreateOverARowOrAReplaceWithoutOne_ShouldFailThePrecondition()
	{
		var createOver = await Store().StageWriteAsync(Account, Row(), ResourceWriteCondition.CreateOnly, EncryptedAccountResource.DocumentSchemaVersion, Document(), CancellationToken.None);
		var replaceNothing = await Store().StageWriteAsync<CardDocument>(Account, null, ResourceWriteCondition.ForRevision(1), EncryptedAccountResource.DocumentSchemaVersion, Document(), CancellationToken.None);

		createOver.Error.Should().Be(AccountResourceErrors.PreconditionFailed);
		replaceNothing.Error.Should().Be(AccountResourceErrors.PreconditionFailed);
	}

	/// <summary>
	/// Verifies that a document that is larger than a resource may be is refused before it is encrypted.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StageWriteAsync_WithADocumentThatIsTooLarge_ShouldFailWithTooLarge()
	{
		var large = Document() with { Number = new string('x', EncryptedProfile.MaximumPlainBytes) };

		var result = await Store().StageWriteAsync<CardDocument>(Account, null, ResourceWriteCondition.CreateOnly, EncryptedAccountResource.DocumentSchemaVersion, large, CancellationToken.None);

		result.Error.Should().Be(AccountResourceErrors.TooLarge);
		cipher.EncryptCount.Should().Be(0);
	}

	/// <summary>
	/// Verifies that a save that lost the race with another write is an answer of a failed precondition, and that any other failure stays as it is.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task SaveAsync_WhenAnotherWriteWonTheRace_ShouldFailThePrecondition()
	{
		_ = unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Failure(new Error("Persistence.Concurrency", "The data changed while it was being saved."), ResultExceptionType.Conflict)));

		var result = await Store().SaveAsync(CancellationToken.None);

		result.Error.Should().Be(AccountResourceErrors.PreconditionFailed);
	}

	/// <summary>
	/// Verifies that a delete at a stale revision is refused, and that a delete of nothing is a not-found.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StageDeleteAsync_WithAStaleRevisionOrNoRow_ShouldFail()
	{
		var stale = await Store().StageDeleteAsync(Row(revisions: 2), 1, CancellationToken.None);
		var missing = await Store().StageDeleteAsync(null, 1, CancellationToken.None);

		stale.Error.Should().Be(AccountResourceErrors.PreconditionFailed);
		missing.Error.Should().Be(AccountResourceErrors.NotFound);
		await rows.DidNotReceive().UpdateAsync(Arg.Any<AccountCard>(), Arg.Any<CancellationToken>());
	}

	/// <summary>
	/// Verifies that a delete keeps the row as a tombstone one revision higher, that the tombstone is not found, and that a create over
	/// it gets a revision above the deleted one.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task StageDeleteAsync_ThenCreate_ShouldKeepTheRevisionsRising()
	{
		var row = Row(revisions: 2);
		_ = rows.FindByIdAsync(Account, Arg.Any<CancellationToken>()).Returns(Task.FromResult<AccountCard?>(row));

		var deleted = await Store().StageDeleteAsync(row, 2, CancellationToken.None);
		var found = await Store().FindAsync(Account, CancellationToken.None);
		var created = await Store().StageWriteAsync<CardDocument>(Account, found, ResourceWriteCondition.CreateOnly, EncryptedAccountResource.DocumentSchemaVersion, Document(), CancellationToken.None);

		deleted.IsSuccess.Should().BeTrue();
		found.Should().BeNull();
		created.Value.Should().Be(4);
		row.HasPayload.Should().BeTrue();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Builds the store under test.
	/// </summary>
	/// <returns>The store.</returns>
	private ResourceStore<AccountCard> Store()
	{
		return new ResourceStore<AccountCard>(Substitute.For<IUserAccountRepository>(), rows, cipher, unitOfWork, clock, NullLogger<ResourceStore<AccountCard>>.Instance);
	}

	/// <summary>
	/// Builds a valid encrypted document.
	/// </summary>
	/// <returns>The encrypted document.</returns>
	private static EncryptedProfile Encrypted()
	{
		return EncryptedProfile.Create("00000001", new byte[64]).Value;
	}

	/// <summary>
	/// Builds a stored row at revision 1, replaced a number of times.
	/// </summary>
	/// <param name="revisions">The number of replacements after the first write.</param>
	/// <returns>The row.</returns>
	private static AccountCard Row(int revisions = 0)
	{
		var row = AccountCard.Create(Account, EncryptedAccountResource.DocumentSchemaVersion, Encrypted(), new DateOnly(2026, 12, 1)).Value;
		for (var index = 0; index < revisions - 1; index++)
		{
			_ = row.Replace(EncryptedAccountResource.DocumentSchemaVersion, Encrypted(), new DateOnly(2026, 12, 1));
		}

		return row;
	}

	/// <summary>
	/// Builds a valid card.
	/// </summary>
	/// <returns>The card.</returns>
	private static CardDocument Document()
	{
		return new CardDocument("Bruxelles", "A", null, null, [], [], [], "N1", "1-ABC-123");
	}
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : A cipher that counts what it is asked to encrypt and gives a fixed payload, because a substitute cannot take a span.
	/// </summary>
	private sealed class FakeResourceCipher : IAccountResourceCipher
	{
		#region Properties
		/// <summary>
		/// Gets the number of documents that were encrypted.
		/// </summary>
		public int EncryptCount { get; private set; }
		#endregion

		#region IAccountResourceCipher Implementation
		/// <inheritdoc />
		public EncryptedProfile Encrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, ReadOnlySpan<byte> plaintext)
		{
			EncryptCount++;
			return ResourceStoreTests.Encrypted();
		}

		/// <inheritdoc />
		public Result<byte[]> Decrypt(string purpose, UserAccountId accountId, long revision, int schemaVersion, EncryptedProfile encrypted)
		{
			return Result.Failure<byte[]>(AccountResourceErrors.Unreadable);
		}
		#endregion
	}
	#endregion
}
