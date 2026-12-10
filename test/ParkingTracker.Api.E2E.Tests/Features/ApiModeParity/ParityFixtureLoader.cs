using System.Text.Json;
using System.Text.Json.Nodes;
using ParkingTracker.Backend.Application.Features.DatasetSnapshots.Models;
using ParkingTracker.Domain.Features.Sectors.ValueObjects;
using ParkingTracker.Domain.Features.Sectors.ValueObjects.OfficialLists;
using ParkingTracker.Infrastructure.Features.ParkingDataApi;
using ParkingTracker.Infrastructure.Tests.Features.SpotDecisions.Parity;
using ParkingTracker.Infrastructure.Upstream.Features.PaidHours;
using ParkingTracker.Infrastructure.Upstream.Features.Shared.Http;
using ParkingTracker.Infrastructure.Upstream.Features.Zones;
using Pivot.Framework.Domain.Shared;

namespace ParkingTracker.Api.E2E.Tests.Features.ApiModeParity;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Turns the responses recorded for a parity scenario into the rows a refresh job would publish. Each recorded GET is
///              sorted into its source by its address (the builders of <see cref="SourceRequests"/> give the addresses), read
///              with the shared parsers (the candidate methods for rules and works, so that their validity is kept), and the rows
///              of the answers of one source are joined by feature identifier in the order they were first seen. A source with a
///              recorded failure (a status that is not 2xx, or a body the parser refuses) is not published. A City document is
///              stored only when its recorded download was a 2xx PDF, or, when only its headers were recorded, with those
///              headers and a placeholder hash that is never compared because the headers already say the document is the same.
/// </summary>
internal static class ParityFixtureLoader
{
	#region Constants
	/// <summary>
	/// The hash stored for a document whose download was not recorded.
	/// </summary>
	private static readonly string UnknownHash = new('0', 64);
	#endregion

	#region Public Methods
	/// <summary>
	/// Reads the recorded answers of a scenario into the rows to publish.
	/// </summary>
	/// <param name="scenario">The recorded scenario.</param>
	/// <returns>The rows of every source that is published for the scenario.</returns>
	/// <exception cref="InvalidOperationException">A recorded request belongs to no known source.</exception>
	public static ParityFixtureData Load(ParityScenario scenario)
	{
		ArgumentNullException.ThrowIfNull(scenario);
		var recordings = ReadRecordings(scenario.Directory);
		var data = new ParityFixtureData();
		var gets = recordings.Where(recording => string.Equals(recording.Method, "GET", StringComparison.Ordinal) && !IsDocument(recording.Url)).ToList();

		data.Zones = ReadSource(data, "Zones", Of(gets, "ParkingBrussels:regulation_zones"), UpstreamService.ParkingBrussels, ZoneSurfaceParser.What, ZoneSurfaceParser.What, ZoneSurfaceParser.Parse);
		data.Spaces = ReadSource(data, "Spaces", Of(gets, "ParkingBrussels:on_street"), UpstreamService.ParkingBrussels, ReservedSpaceParser.What, ReservedSpaceParser.What, ReservedSpaceParser.Parse);
		data.Mailles = ReadSource(data, "Mailles", Of(gets, "ParkingBrussels:permit_secteurs_mailles").Where(recording => !recording.Url.Contains("propertyName=", StringComparison.Ordinal)).ToList(), UpstreamService.ParkingBrussels, SectorMailleParser.What, SectorMailleParser.What, SectorMailleParser.Parse);
		data.AddressPoints = ReadSource(data, "AddressPoints", Of(gets, "bm_urbis:urbadm_adpt"), UpstreamService.Urbis, AddressPointParser.What, AddressPointParser.What, AddressPointParser.Parse);
		data.CarParks = ReadSource(data, "CarParks", Of(gets, "bm_parking:parkingpublic"), UpstreamService.Mobility, CarParkParser.What, CarParkParser.What, CarParkParser.Parse);
		data.Chargers = ReadSource(data, "Chargers", Of(gets, "bm_equipment:evse"), UpstreamService.Mobility, ChargingPointParser.What, ChargingPointParser.What, ChargingPointParser.Parse);

		var rules = ReadSource(data, "Rules", gets.Where(recording => recording.Url.StartsWith(SourceRequests.RulesApi, StringComparison.Ordinal)).ToList(), UpstreamService.ParkingRules, ParkingRuleParser.What, ParkingRuleParser.What, ParkingRuleParser.ParseCandidates);
		data.Rules = rules?.Select(candidate => new ParkingRuleEntry(candidate.Code, candidate.Rule, candidate.ActiveFrom, candidate.DisabledOn)).ToList();

		var roadworks = ReadSource(data, "Works", Of(gets, "bm_osiris:chantiers_actu"), UpstreamService.Mobility, WorkItemParser.RoadworksWhat, ParkingDataApiClient.WorksWhat, WorkItemParser.ParseRoadworkCandidates);
		var events = ReadSource(data, "Works", Of(gets, "bm_traffic:events"), UpstreamService.Mobility, WorkItemParser.EventsWhat, ParkingDataApiClient.WorksWhat, WorkItemParser.ParseEventCandidates);
		data.Works = roadworks is null || events is null ? null : [.. roadworks.Concat(events).Select(candidate => new WorkEntry(candidate.Item, candidate.StartsAt, candidate.EndsAt))];

		data.Documents = ReadDocuments(data, recordings);
		return data;
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One recorded request and its answer, kept together so the loader can sort the answers by source.
	/// </summary>
	/// <param name="Method">The HTTP method.</param>
	/// <param name="Url">The request address.</param>
	/// <param name="Response">The recorded answer.</param>
	private sealed record Recording(string Method, string Url, RecordedResponse Response);

	/// <summary>
	/// Reads every recorded request of a scenario directory, in file order.
	/// </summary>
	/// <param name="directory">The scenario directory.</param>
	/// <returns>The recordings.</returns>
	private static List<Recording> ReadRecordings(string directory)
	{
		var recordings = new List<Recording>();
		foreach (var file in Directory.EnumerateFiles(directory, "*.json").Where(path => !string.Equals(Path.GetFileName(path), "scenario.json", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
		{
			using var document = JsonDocument.Parse(File.ReadAllText(file));
			var root = document.RootElement;
			recordings.Add(new Recording(root.GetProperty("method").GetString()!, root.GetProperty("url").GetString()!, RecordedResponse.From(root)));
		}

		return recordings;
	}

	/// <summary>
	/// Tells whether an address is one of the City documents.
	/// </summary>
	/// <param name="url">The request address.</param>
	/// <returns><see langword="true"/> for a document of bruxelles.be.</returns>
	private static bool IsDocument(string url) => url.Contains("bruxelles.be", StringComparison.Ordinal);

	/// <summary>
	/// Picks the recordings of one layer by its type name, or fails for an address that is not a known source.
	/// </summary>
	/// <param name="gets">The recorded GET requests that are not documents.</param>
	/// <param name="typeName">The WFS type name of the layer.</param>
	/// <returns>The recordings of the layer.</returns>
	private static List<Recording> Of(List<Recording> gets, string typeName)
	{
		var known = new[] { "ParkingBrussels:regulation_zones", "ParkingBrussels:on_street", "ParkingBrussels:permit_secteurs_mailles", "bm_urbis:urbadm_adpt", "bm_parking:parkingpublic", "bm_equipment:evse", "bm_osiris:chantiers_actu", "bm_traffic:events" };
		var unknown = gets.FirstOrDefault(recording => !recording.Url.StartsWith(SourceRequests.RulesApi, StringComparison.Ordinal) && !known.Any(name => recording.Url.Contains($"typeNames={name}", StringComparison.Ordinal)));
		return unknown is not null
			? throw new InvalidOperationException($"The recorded request belongs to no known source: {unknown.Url}")
			: gets.Where(recording => recording.Url.Contains($"typeNames={typeName}", StringComparison.Ordinal)).ToList();
	}

	/// <summary>
	/// Reads the answers of one source. The source is not published when nothing was recorded or an answer failed; a failure is
	/// kept with both wordings. The rows of several answers are read from one body with the features joined by identifier.
	/// </summary>
	/// <typeparam name="TRow">The row type the parser gives.</typeparam>
	/// <param name="data">The data that collects the failures.</param>
	/// <param name="source">The name of the source.</param>
	/// <param name="recordings">The recorded answers of the source.</param>
	/// <param name="service">The upstream service, for the failure message.</param>
	/// <param name="what">The name of the data upstream.</param>
	/// <param name="apiWhat">The name of the data in the messages of the adapter.</param>
	/// <param name="parse">Reads a body.</param>
	/// <returns>The rows, or <see langword="null"/> when the source is not published.</returns>
	private static IReadOnlyList<TRow>? ReadSource<TRow>(
		ParityFixtureData data,
		string source,
		List<Recording> recordings,
		UpstreamService service,
		string what,
		string apiWhat,
		Func<string, Result<IReadOnlyList<TRow>>> parse)
	{
		if (recordings.Count == 0)
		{
			return null;
		}

		foreach (var recording in recordings)
		{
			var read = recording.Response.ToSourceResponse().Read(service, what, parse);
			if (read.IsFailure)
			{
				data.Unpublished.Add(new UnpublishedSource(source, read.Error.Message, ParkingApiFailures.Stale(apiWhat).Message));
				return null;
			}
		}

		var body = recordings.Count == 1 ? recordings[0].Response.Body! : MergeFeatures(recordings.Select(recording => recording.Response.Body!).ToList());
		return parse(body).Value;
	}

	/// <summary>
	/// Joins the features of several GeoJSON bodies by feature identifier, the first answer of a feature winning.
	/// </summary>
	/// <param name="bodies">The bodies.</param>
	/// <returns>One body with the first body's other properties and the joined features.</returns>
	private static string MergeFeatures(List<string> bodies)
	{
		var merged = JsonNode.Parse(bodies[0])!.AsObject();
		var features = new JsonArray();
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (var body in bodies)
		{
			foreach (var feature in JsonNode.Parse(body)!["features"]!.AsArray())
			{
				var key = feature!["id"]?.ToString() ?? feature.ToJsonString();
				if (seen.Add(key))
				{
					features.Add(feature.DeepClone());
				}
			}
		}

		merged["features"] = features;
		return merged.ToJsonString();
	}

	/// <summary>
	/// Reads the City documents the server would store: those whose recorded download was a 2xx PDF, with its hash, and those
	/// with only recorded headers, with a placeholder hash.
	/// </summary>
	/// <param name="data">The data that collects the failures.</param>
	/// <param name="recordings">Every recording of the scenario.</param>
	/// <returns>The fingerprints, or <see langword="null"/> when no document is stored.</returns>
	private static List<SourceFingerprint>? ReadDocuments(ParityFixtureData data, List<Recording> recordings)
	{
		var fingerprints = new List<SourceFingerprint>();
		foreach (var group in recordings.Where(recording => IsDocument(recording.Url)).GroupBy(recording => recording.Url, StringComparer.Ordinal))
		{
			var head = group.FirstOrDefault(recording => string.Equals(recording.Method, "HEAD", StringComparison.Ordinal))?.Response;
			var download = group.FirstOrDefault(recording => string.Equals(recording.Method, "GET", StringComparison.Ordinal))?.Response;
			if (download is { Status: >= 200 and < 300, IsPdf: true })
			{
				fingerprints.Add(new SourceFingerprint(group.Key, download.ETag ?? head?.ETag, 0, download.LastModified ?? head?.LastModified, download.BodySha256!));
			}
			else if (download is null && head is { Status: >= 200 and < 300 })
			{
				fingerprints.Add(new SourceFingerprint(group.Key, head.ETag, 0, head.LastModified, UnknownHash));
			}
			else
			{
				var failed = download ?? head!;
				var upstream = download is { Status: >= 200 and < 300 }
					? OfficialListStatus.NotAPdfReason
					: SourceFailures.HttpStatus(UpstreamService.City, ParkingDataApiClient.DocumentsWhat, failed.Status).Message;
				data.Unpublished.Add(new UnpublishedSource("CityDocuments", upstream, ParkingApiFailures.NotStored(ParkingDataApiClient.DocumentsWhat).Message));
			}
		}

		return fingerprints.Count == 0 ? null : fingerprints;
	}
	#endregion
}
