using Microsoft.Extensions.Time.Testing;
using ParkingTracker.AdminWeb.Features.Authentication.Sessions;
using ParkingTracker.Contracts.Features.Sessions;

namespace ParkingTracker.AdminWeb.Tests.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="AdminSessionStore"/>: random identifiers, the eight hour limit and removal.
/// </summary>
public sealed class AdminSessionStoreTests
{
	#region Fields
	/// <summary>
	/// The clock the store reads.
	/// </summary>
	private readonly FakeTimeProvider clock = new(new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero));
	#endregion

	#region Tests
	/// <summary>
	/// Verifies that a created session can be read back with its tokens.
	/// </summary>
	[Fact]
	public void TryGet_CreatedSession_ShouldReturnTheTokens()
	{
		var store = new AdminSessionStore(clock);

		var id = store.Create(Tokens());

		store.TryGet(id, out var session).Should().BeTrue();
		session!.Tokens.AccessToken.Should().Be("access");
		session.Tokens.RefreshToken.Should().Be("refresh");
	}

	/// <summary>
	/// Verifies that two sessions never share an identifier and that the identifier is long enough to be unguessable.
	/// </summary>
	[Fact]
	public void Create_TwoSessions_ShouldGiveDifferentLongIdentifiers()
	{
		var store = new AdminSessionStore(clock);

		var first = store.Create(Tokens());
		var second = store.Create(Tokens());

		first.Should().NotBe(second);
		first.Length.Should().BeGreaterThanOrEqualTo(43);
	}

	/// <summary>
	/// Verifies that a session ends eight hours after it started, whatever the activity.
	/// </summary>
	[Fact]
	public void TryGet_AfterTheLifetime_ShouldReturnFalse()
	{
		var store = new AdminSessionStore(clock);
		var id = store.Create(Tokens());

		clock.Advance(AdminSessionStore.SessionLifetime - TimeSpan.FromSeconds(1));
		store.TryGet(id, out _).Should().BeTrue();
		clock.Advance(TimeSpan.FromSeconds(1));

		store.TryGet(id, out _).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that a removed, unknown, empty or missing identifier finds nothing.
	/// </summary>
	[Fact]
	public void TryGet_RemovedOrUnknown_ShouldReturnFalse()
	{
		var store = new AdminSessionStore(clock);
		var id = store.Create(Tokens());

		store.Remove(id);
		store.Remove(null);
		store.Remove("unknown");

		store.TryGet(id, out _).Should().BeFalse();
		store.TryGet("unknown", out _).Should().BeFalse();
		store.TryGet(string.Empty, out _).Should().BeFalse();
		store.TryGet(null, out _).Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the tokens of a new session.
	/// </summary>
	/// <returns>The tokens.</returns>
	private SessionResponse Tokens() => new("access", clock.GetUtcNow().AddMinutes(15), "refresh");
	#endregion
}
