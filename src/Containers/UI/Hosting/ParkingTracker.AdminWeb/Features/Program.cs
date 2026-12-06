using ParkingTracker.AdminWeb.Features.Hosting;

namespace ParkingTracker.AdminWeb;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The entry point of the admin web app. It only wires: <see cref="AdminWebHostExtensions"/> holds the registrations and the
///              request pipeline, so the host tests start the same composition.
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
	/// Builds and runs the admin app.
	/// </summary>
	/// <param name="args">The command-line arguments.</param>
	public static void Main(string[] args)
	{
		var builder = WebApplication.CreateBuilder(args);
		builder.AddParkingAdminWeb();
		var app = builder.Build();
		app.UseParkingAdminWeb();
		app.Run();
	}
	#endregion
}
