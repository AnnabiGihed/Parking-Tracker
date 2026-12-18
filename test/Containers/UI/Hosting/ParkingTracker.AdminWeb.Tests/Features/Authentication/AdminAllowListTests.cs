using Microsoft.Extensions.Options;
using ParkingTracker.AdminWeb.Features.Authentication;
using ParkingTracker.AdminWeb.Features.Authentication.AllowList;

namespace ParkingTracker.AdminWeb.Tests.Features.Authentication;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Unit tests of <see cref="AdminAllowList"/>: one raw subject per line, compared exactly, with nothing listed meaning nobody.
/// </summary>
public sealed class AdminAllowListTests
{
	#region Tests
	/// <summary>
	/// Verifies that every listed line is an admin, whatever the line ending or the spaces around it.
	/// </summary>
	[Fact]
	public void Contains_ListedSubjects_ShouldBeTrue()
	{
		var list = Create("111\r\n  222  \n\n333");

		list.Contains("111").Should().BeTrue();
		list.Contains("222").Should().BeTrue();
		list.Contains("333").Should().BeTrue();
	}

	/// <summary>
	/// Verifies that a subject that is not listed, or only looks like a listed one, is refused.
	/// </summary>
	/// <param name="subject">The subject to check.</param>
	[Theory]
	[InlineData("11")]
	[InlineData("1111")]
	[InlineData("")]
	[InlineData(null)]
	public void Contains_OtherSubjects_ShouldBeFalse(string? subject)
	{
		Create("111").Contains(subject).Should().BeFalse();
	}

	/// <summary>
	/// Verifies that an empty or missing list admits nobody.
	/// </summary>
	/// <param name="subjects">The configured text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  \n \r\n")]
	public void Contains_NothingListed_ShouldBeFalseForEveryone(string? subjects)
	{
		Create(subjects).Contains("111").Should().BeFalse();
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Creates the list from the configured text.
	/// </summary>
	/// <param name="subjects">The configured text.</param>
	/// <returns>The allow-list.</returns>
	private static AdminAllowList Create(string? subjects) => new(Options.Create(new AdminOptions { Subjects = subjects }));
	#endregion
}
