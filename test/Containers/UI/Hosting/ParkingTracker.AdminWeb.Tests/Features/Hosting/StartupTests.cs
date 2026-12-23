using System.Net;
using Microsoft.Extensions.Options;

namespace ParkingTracker.AdminWeb.Tests.Features.Hosting;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Host tests of the start-up checks: outside Development the app refuses to start without the Google client ID and
///              secret, the Hangfire connection string, the address of the API and the proxy key, and the message names the missing key
///              and never a value. Development starts without them, and the health endpoints answer whatever the storage does.
/// </summary>
[Collection(AdminHostGroup.Name)]
public sealed class StartupTests
{
	#region Test Infrastructure
	/// <summary>
	/// A secret value no message may contain.
	/// </summary>
	private const string SecretValue = "never-print-this-value";
	#endregion

	#region Refusal Tests
	/// <summary>
	/// Verifies that a missing setting stops the host at start in Production and that the message names the key and holds no value.
	/// </summary>
	/// <param name="missingKey">The setting that is left out.</param>
	[Theory]
	[InlineData("Authentication:Google:ClientId")]
	[InlineData("Authentication:Google:ClientSecret")]
	[InlineData("ConnectionStrings:Hangfire")]
	[InlineData("AdminApi:BaseAddress")]
	[InlineData("ReverseProxy:Key")]
	public void Start_InProductionWithoutASetting_ShouldRefuseAndNameTheKey(string missingKey)
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal) { ["Authentication:Google:ClientSecret"] = SecretValue };
		settings[missingKey] = null;
		using var factory = new AdminWebFactory(settings: settings);

		var failure = Record.Exception(() => factory.CreateSiteClient());

		failure.Should().NotBeNull();
		var message = Flatten(failure);
		message.Should().Contain(missingKey);
		message.Should().NotContain(SecretValue);
	}
	#endregion

	#region Development Tests
	/// <summary>
	/// Verifies that Development starts without the storage connection, the address of the API (its appsettings file names one), the proxy key and the Google client settings, and answers the liveness probe.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Start_InDevelopmentWithoutSettings_ShouldStart()
	{
		var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["Authentication:Google:ClientId"] = null,
			["Authentication:Google:ClientSecret"] = null,
			["ConnectionStrings:Hangfire"] = null,
			["AdminApi:BaseAddress"] = null,
			["ReverseProxy:Key"] = null,
		};
		using var factory = new AdminWebFactory("Development", settings);
		using var client = factory.CreateSiteClient();

		using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.OK);
	}

	/// <summary>
	/// Verifies that readiness is unhealthy while the storage cannot be reached, and that it says nothing more than a status.
	/// </summary>
	/// <returns>A task that completes when the assertions have run.</returns>
	[Fact]
	public async Task Ready_WhenTheStorageIsUnreachable_ShouldAnswer503WithoutDetails()
	{
		using var factory = new AdminWebFactory();
		using var client = factory.CreateSiteClient();

		using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative));

		response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
		(await response.Content.ReadAsStringAsync()).Should().Be("Unhealthy");
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Joins the messages of an exception and its inner exceptions.
	/// </summary>
	/// <param name="exception">The exception.</param>
	/// <returns>The messages.</returns>
	private static string Flatten(Exception exception)
	{
		var messages = new List<string>();
		for (var current = exception; current is not null; current = current.InnerException!)
		{
			messages.Add(current is OptionsValidationException validation ? string.Join(' ', validation.Failures) : current.Message);
		}

		return string.Join(' ', messages);
	}
	#endregion
}
