using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ParkingTracker.RefreshJobs.Tests;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The one place that takes the Hangfire server out of the jobs host for the tests that must see a job stay in the queue.
/// </summary>
public static class HangfireServerRemoval
{
	#region Public Methods
	/// <summary>
	/// Removes the Hangfire server from the services of the jobs host, so the host still enqueues and registers jobs but never runs
	/// one. The server is registered by a factory, so it is found by the type that factory returns; the scheduler of the recurring jobs
	/// is not touched.
	/// </summary>
	/// <param name="services">The services of the jobs host.</param>
	public static void Remove(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);
		var servers = services.Where(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationFactory?.Method.ReturnType == typeof(BackgroundJobServerHostedService)).ToList();
		servers.Should().ContainSingle("the jobs host registers exactly one Hangfire server");
		_ = services.Remove(servers[0]);
	}
	#endregion
}
