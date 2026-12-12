using System.Text;

namespace ParkingTracker.ViewModels.Features.Shared.TestHooks;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 11-2026
/// Purpose     : The script that defines <c>window.ptTest</c> in the web view, built from one list of hook names so that the script and
///              the <c>[JSInvokable]</c> methods of the host cannot drift apart (a unit test compares them). The host evaluates the
///              script, then calls <see cref="InstallFunction"/> with a reference to its bridge object.
/// </summary>
public static class TestHookScript
{
	#region Constants
	/// <summary>
	/// The name of the global function that the script defines and the host calls with the bridge reference.
	/// </summary>
	public const string InstallFunction = "__ptTestInstall";

	/// <summary>
	/// The hooks: the name the test calls on <c>window.ptTest</c> and the name of the <c>[JSInvokable]</c> method behind it.
	/// </summary>
	public static readonly IReadOnlyList<(string JsName, string DotNetName)> Hooks =
	[
		("setCard", "SetCard"),
		("getCard", "GetCard"),
		("decide", "Decide"),
		("freeSpots", "FreeSpots"),
		("officialList", "OfficialList"),
		("platformStatus", "PlatformStatus"),
		("screenState", "ScreenState"),
		("startTimer", "StartTimer"),
		("parseCardText", "ParseCardText"),
		("seedReferenceData", "SeedReferenceData"),
		("getCar", "GetCar"),
		("migration", "Migration"),
		("dbMigration", "DbMigration"),
		("injectTransition", "InjectTransition"),
		("parkingState", "ParkingState"),
	];
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds the script with the hooks of <see cref="Hooks"/> only.
	/// </summary>
	/// <returns>JavaScript that defines the global function <see cref="InstallFunction"/>; calling it with a .NET object reference sets <c>window.ptTest</c>.</returns>
	public static string Build() => Build([]);

	/// <summary>
	/// Builds the script with the hooks of <see cref="Hooks"/> and more, which the host lists itself. The hooks of the session and of the
	/// data source are listed by the host and not here, so that their names exist only in a build made with the test hooks.
	/// </summary>
	/// <param name="extraHooks">The name the test calls and the name of the <c>[JSInvokable]</c> method behind it, for each extra hook.</param>
	/// <returns>JavaScript that defines the global function <see cref="InstallFunction"/>; calling it with a .NET object reference sets <c>window.ptTest</c>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="extraHooks"/> is <see langword="null"/>.</exception>
	public static string Build(IReadOnlyList<(string JsName, string DotNetName)> extraHooks)
	{
		ArgumentNullException.ThrowIfNull(extraHooks);
		var script = new StringBuilder();
		script.Append("window.").Append(InstallFunction).Append(" = function (ref) { window.ptTest = {");
		foreach (var (jsName, dotNetName) in Hooks.Concat(extraHooks))
		{
			script.Append(' ').Append(jsName).Append(": (...args) => ref.invokeMethodAsync('").Append(dotNetName).Append("', ...args),");
		}

		script.Append(" }; };");
		return script.ToString();
	}
	#endregion
}
