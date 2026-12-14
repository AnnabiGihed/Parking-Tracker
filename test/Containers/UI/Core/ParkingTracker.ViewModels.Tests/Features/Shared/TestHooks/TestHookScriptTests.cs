using ParkingTracker.ViewModels.Features.Shared.TestHooks;

namespace ParkingTracker.ViewModels.Tests.Features.Shared.TestHooks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : Unit tests for <see cref="TestHookScript"/>: the script defines <c>window.ptTest</c> with every hook the emulator test
///              uses, each one calling the <c>[JSInvokable]</c> method of the same list entry.
/// </summary>
public sealed class TestHookScriptTests
{
	#region Build Tests
	/// <summary>
	/// Verifies that the script defines the install function and every hook, calling the matching .NET method.
	/// </summary>
	[Fact]
	public void Build_ShouldDefineEveryHookOnWindowPtTest()
	{
		var script = TestHookScript.Build();

		script.Should().Contain("window.__ptTestInstall = function (ref)").And.Contain("window.ptTest = {");
		foreach (var (jsName, dotNetName) in TestHookScript.Hooks)
		{
			script.Should().Contain($"{jsName}: (...args) => ref.invokeMethodAsync('{dotNetName}', ...args)");
		}
	}

	/// <summary>
	/// Verifies that the hooks are the ones the emulator tests call, with the two of the parking detection.
	/// </summary>
	[Fact]
	public void Hooks_ShouldBeTheOnesOfTheEmulatorTests()
	{
		TestHookScript.Hooks.Select(h => h.JsName).Should().Equal("setCard", "getCard", "decide", "freeSpots", "officialList", "platformStatus", "screenState", "startTimer", "parseCardText", "seedReferenceData", "getCar", "migration", "dbMigration", "injectTransition", "parkingState");
	}

	/// <summary>
	/// Verifies that the hooks a host adds are defined next to the common ones, and that a missing list is rejected.
	/// </summary>
	[Fact]
	public void Build_WithExtraHooks_ShouldDefineThemToo()
	{
		var script = TestHookScript.Build([("extra", "Extra")]);

		script.Should().Contain("extra: (...args) => ref.invokeMethodAsync('Extra', ...args)").And.Contain("setCard:");
		TestHookScript.Build().Should().NotContain("extra:");
		var act = () => TestHookScript.Build(null!); // null on purpose: proves the guard clause rejects it
		act.Should().Throw<ArgumentNullException>();
	}
	#endregion
}
