using ParkingTracker.Backend.Application.Features.Accounts.Services;

namespace ParkingTracker.Backend.Application.Tests.Features.AccountResources;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="ProfileComposer.ComposeRevision"/> (ADR-0043): the revision of the composed profile is the same for
///              the same three revisions, differs when one of them differs even when the sum is the same, and is positive.
/// </summary>
public sealed class ProfileComposerRevisionTests
{
	#region Tests
	/// <summary>
	/// Verifies that the same revisions give the same value.
	/// </summary>
	[Fact]
	public void ComposeRevision_WithTheSameRevisions_ShouldGiveTheSameValue()
	{
		ProfileComposer.ComposeRevision(3, 2, 1).Should().Be(ProfileComposer.ComposeRevision(3, 2, 1));
	}

	/// <summary>
	/// Verifies that two combinations with the same sum give different values, and that every change of one revision changes the value.
	/// </summary>
	[Fact]
	public void ComposeRevision_WithTheSameSumButOtherRevisions_ShouldGiveOtherValues()
	{
		var values = new[]
		{
			ProfileComposer.ComposeRevision(1, 2, 0),
			ProfileComposer.ComposeRevision(2, 1, 0),
			ProfileComposer.ComposeRevision(0, 1, 2),
			ProfileComposer.ComposeRevision(1, 1, 1),
			ProfileComposer.ComposeRevision(1, 2, 1),
		};

		values.Distinct().Should().HaveCount(values.Length);
		values.Should().OnlyContain(value => value > 0);
	}
	#endregion
}
