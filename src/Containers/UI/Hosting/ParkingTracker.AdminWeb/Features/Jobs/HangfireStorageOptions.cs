namespace ParkingTracker.AdminWeb.Features.Jobs;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The connection of the admin app to the Hangfire storage, for the read-only dashboard and the readiness check. It is the
///              connection string <c>ConnectionStrings:Hangfire</c>, which on the server is the secret file
///              <c>ConnectionStrings__Hangfire</c> for the role <c>pt_admin_hangfire</c> that can only read the <c>hangfire</c> schema.
/// </summary>
public sealed class HangfireStorageOptions
{
	#region Constants
	/// <summary>
	/// The name of the connection string.
	/// </summary>
	public const string ConnectionName = "Hangfire";
	#endregion

	#region Properties
	/// <summary>
	/// Gets or sets the connection string of the Hangfire storage; empty when none is configured.
	/// </summary>
	public string? ConnectionString { get; set; }
	#endregion
}
