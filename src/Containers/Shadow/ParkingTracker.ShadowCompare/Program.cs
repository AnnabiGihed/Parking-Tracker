using ParkingTracker.ShadowCompare.Features.Hosting;

namespace ParkingTracker.ShadowCompare;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The entry point of the comparison host. It only wires: <see cref="ShadowHostExtensions"/> holds the registrations, so
///              the host tests can start the same composition.
/// </summary>
public sealed class Program
{
	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="Program"/> class; private, because the type exists for its entry point and as the anchor of the host tests.
	/// </summary>
	private Program()
	{
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Builds and runs the comparison host.
	/// </summary>
	/// <param name="args">The command-line arguments.</param>
	public static void Main(string[] args)
	{
		var builder = Host.CreateApplicationBuilder(args);
		builder.AddShadowCompare();
		using var host = builder.Build();
		host.Run();
	}
	#endregion
}
