using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ParkingTracker.RefreshJobs.Tests.Features.Refresh;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Replays recorded upstream answers in place of the network. The City documents are answered by file name. A page is found by the layer in the address and its start
///              index or offset; a page that was not recorded answers 404. A reply can be an answer, a delay (which ends when the call is
///              cancelled, so it models a service that does not answer) or an exception. It counts the requests, keeps their addresses and
///              measures the most requests in flight at once.
/// </summary>
internal sealed partial class RecordedUpstreamHandler : HttpMessageHandler
{
	#region Static Instances
	/// <summary>
	/// The hosts the pipeline may ask; a request to any other host fails the test.
	/// </summary>
	private static readonly string[] KnownHosts = ["api.mobility.brussels", "data.mobility.brussels", "opendata.rdw.nl", "ows.parking.brussels", "www.bruxelles.be"];

	/// <summary>
	/// The part of an address that names each layer.
	/// </summary>
	private static readonly (string Marker, string Layer)[] Layers =
	[
		("regulations_rules", "rules"), ("chantiers_actu", "roadworks"), ("bm_traffic:events", "events"), ("parkingpublic", "carparks"), ("bm_equipment:evse", "chargers"), ("urbadm_mu", "outlines"),
		("permit_secteurs_mailles", "mailles"), ("regulation_zones", "zones"), ("on_street", "spaces"), ("urbadm_adpt", "addresses"), ("m9d7-ebf2", "models"),
	];
	#endregion

	#region Fields
	/// <summary>
	/// The replies by layer and start index.
	/// </summary>
	private readonly Dictionary<(string Layer, int Start), Reply> replies = [];

	/// <summary>
	/// The replies of the City documents by file name.
	/// </summary>
	private readonly Dictionary<string, Reply> documents = new(StringComparer.Ordinal);

	/// <summary>
	/// The addresses requested, in order.
	/// </summary>
	private readonly List<Uri> requested = [];

	/// <summary>
	/// The value of the <c>X-App-Token</c> header of each request, in order, or <see langword="null"/> for a request without it.
	/// </summary>
	private readonly List<string?> appTokens = [];

	/// <summary>
	/// The number of requests in flight now.
	/// </summary>
	private int inFlight;

	/// <summary>
	/// The most requests that were in flight at once.
	/// </summary>
	private int peak;
	#endregion

	#region Properties
	/// <summary>
	/// Gets the addresses requested, in order.
	/// </summary>
	public IReadOnlyList<Uri> Requested
	{
		get
		{
			lock (requested)
			{
				return [.. requested];
			}
		}
	}

	/// <summary>
	/// Gets the value of the <c>X-App-Token</c> header of each request, in order, <see langword="null"/> where a request had none.
	/// </summary>
	public IReadOnlyList<string?> AppTokens
	{
		get
		{
			lock (requested)
			{
				return [.. appTokens];
			}
		}
	}

	/// <summary>
	/// Gets the most requests that were in flight at once.
	/// </summary>
	public int PeakConcurrency => Volatile.Read(ref peak);

	/// <summary>
	/// Gets or sets the pause every reply makes before it answers, to let requests overlap.
	/// </summary>
	public TimeSpan Pause { get; set; }
	#endregion

	#region Public Methods
	/// <summary>
	/// Records a successful answer.
	/// </summary>
	/// <param name="layer">The layer: <c>rules</c>, <c>roadworks</c>, <c>events</c>, <c>carparks</c>, <c>chargers</c>, <c>outlines</c>, <c>mailles</c>, <c>zones</c>, <c>spaces</c> or <c>addresses</c>.</param>
	/// <param name="start">The start index or offset of the page.</param>
	/// <param name="body">The body.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler Page(string layer, int start, string body) => Record(layer, start, new Reply(HttpStatusCode.OK, body, TimeSpan.Zero));

	/// <summary>
	/// Records an answer with a status.
	/// </summary>
	/// <param name="layer">The layer.</param>
	/// <param name="start">The start index or offset of the page.</param>
	/// <param name="status">The status.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler Status(string layer, int start, HttpStatusCode status) => Record(layer, start, new Reply(status, string.Empty, TimeSpan.Zero));

	/// <summary>
	/// Records a service that does not answer in time.
	/// </summary>
	/// <param name="layer">The layer.</param>
	/// <param name="start">The start index or offset of the page.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler Silence(string layer, int start) => Record(layer, start, new Reply(HttpStatusCode.OK, string.Empty, TimeSpan.FromMinutes(5)));

	/// <summary>
	/// Records an endless layer: every page from a start index on holds the same full page.
	/// </summary>
	/// <param name="layer">The layer.</param>
	/// <param name="body">The full page.</param>
	/// <param name="pageSize">The page size.</param>
	/// <param name="pages">The number of pages to record.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler Endless(string layer, string body, int pageSize, int pages)
	{
		for (var page = 0; page < pages; page++)
		{
			_ = Page(layer, page * pageSize, body);
		}

		return this;
	}

	/// <summary>
	/// Removes every recorded reply of a layer.
	/// </summary>
	/// <param name="layer">The layer.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler Forget(string layer)
	{
		foreach (var key in replies.Keys.Where(key => string.Equals(key.Layer, layer, StringComparison.Ordinal)).ToList())
		{
			_ = replies.Remove(key);
		}

		return this;
	}

	/// <summary>
	/// Records the default answers of the region: three rules, two car parks, four chargers over three pages, the outlines of
	/// the 19 municipalities and two mailles.
	/// </summary>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler WithRegion()
	{
		return Page("rules", 0, UpstreamFixtures.Collection(UpstreamFixtures.Rule("R1"), UpstreamFixtures.Rule("R2", ",\"active_from\":\"2027-06-01T00:00:00Z\""), UpstreamFixtures.Rule("R3", ",\"disabled_on\":\"2026-01-01T00:00:00Z\"")))
			.Page("carparks", 0, UpstreamFixtures.Collection(UpstreamFixtures.CarPark("A"), UpstreamFixtures.CarPark("B")))
			.Page("carparks", 2, UpstreamFixtures.Collection())
			.Page("chargers", 0, UpstreamFixtures.Collection(UpstreamFixtures.Charger("A"), UpstreamFixtures.Charger("B")))
			.Page("chargers", 2, UpstreamFixtures.Collection(UpstreamFixtures.Charger("C"), UpstreamFixtures.Charger("D")))
			.Page("chargers", 4, UpstreamFixtures.Collection())
			.Page("outlines", 0, UpstreamFixtures.Collection(UpstreamFixtures.Outlines()))
			.Page("outlines", 19, UpstreamFixtures.Collection())
			.Page("mailles", 0, UpstreamFixtures.Collection(UpstreamFixtures.Maille("IXLR_1"), UpstreamFixtures.Maille("LIM_AUD_WABO")))
			.Page("mailles", 2, UpstreamFixtures.Collection());
	}

	/// <summary>
	/// Records the default answers of the City of Brussels: three zones, two spaces and three address points, each layer over the
	/// pages of two that the tests use.
	/// </summary>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler WithBruxelles()
	{
		return Page("zones", 0, UpstreamFixtures.Collection(UpstreamFixtures.Zone("1"), UpstreamFixtures.Zone("2")))
			.Page("zones", 2, UpstreamFixtures.Collection(UpstreamFixtures.Zone("3")))
			.Page("spaces", 0, UpstreamFixtures.Collection(UpstreamFixtures.Space(), UpstreamFixtures.Space()))
			.Page("spaces", 2, UpstreamFixtures.Collection())
			.Page("addresses", 0, UpstreamFixtures.Collection(UpstreamFixtures.Address("1"), UpstreamFixtures.Address("2")))
			.Page("addresses", 2, UpstreamFixtures.Collection(UpstreamFixtures.Address("3")));
	}

	/// <summary>
	/// Records the default answers of the works: three roadworks sites and two traffic events, one of them switched off.
	/// </summary>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler WithWorks()
	{
		return Page("roadworks", 0, UpstreamFixtures.Collection(UpstreamFixtures.Site("S1"), UpstreamFixtures.Site("S2")))
			.Page("roadworks", 2, UpstreamFixtures.Collection(UpstreamFixtures.Site("S3")))
			.Page("events", 0, UpstreamFixtures.Collection(UpstreamFixtures.Event("E1"), UpstreamFixtures.Event("E2", active: false)))
			.Page("events", 2, UpstreamFixtures.Collection());
	}

	/// <summary>
	/// Records the answer of the RDW register: the one page of the car models.
	/// </summary>
	/// <param name="body">The JSON array of rows.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler WithVehicleModels(string body) => Page("models", 0, body);

	/// <summary>
	/// Records the default answers of the City documents: every document the check reads, a tiny PDF named after its file.
	/// </summary>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler WithDocuments()
	{
		foreach (var url in TodaysCityDocuments.Urls)
		{
			_ = Document(FileOf(new Uri(url)), "%PDF-1.7 original");
		}

		return this;
	}

	/// <summary>
	/// Records the real City documents of the City sector builder: every street list, the recorded PDF of that file.
	/// </summary>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler WithRecordedCityPdfs()
	{
		foreach (var url in TodaysCityDocuments.StreetListUrls)
		{
			_ = DocumentBytes(FileOf(new Uri(url)), CitySectors.RecordedCityDocuments.Read(url));
		}

		return this;
	}

	/// <summary>
	/// Records a successful answer with binary content for a City document.
	/// </summary>
	/// <param name="file">The file name of the document.</param>
	/// <param name="content">The bytes of the document.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler DocumentBytes(string file, byte[] content)
	{
		documents[file] = new Reply(HttpStatusCode.OK, string.Empty, TimeSpan.Zero, content);
		return this;
	}

	/// <summary>
	/// Records a successful answer for a City document.
	/// </summary>
	/// <param name="file">The file name of the document.</param>
	/// <param name="body">The body.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler Document(string file, string body)
	{
		documents[file] = new Reply(HttpStatusCode.OK, body, TimeSpan.Zero);
		return this;
	}

	/// <summary>
	/// Records an answer with a status for a City document.
	/// </summary>
	/// <param name="file">The file name of the document.</param>
	/// <param name="status">The status.</param>
	/// <returns>The same handler.</returns>
	public RecordedUpstreamHandler DocumentStatus(string file, HttpStatusCode status)
	{
		documents[file] = new Reply(status, string.Empty, TimeSpan.Zero);
		return this;
	}
	#endregion

	#region HttpMessageHandler Overrides
	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		var address = request.RequestUri!;
		if (!KnownHosts.Contains(address.Host, StringComparer.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The test upstream does not know the host {address.Host}.");
		}

		lock (requested)
		{
			requested.Add(address);
			appTokens.Add(request.Headers.TryGetValues("X-App-Token", out var token) ? token.Single() : null);
		}

		var now = Interlocked.Increment(ref inFlight);
		int seen;
		do
		{
			seen = Volatile.Read(ref peak);
		}
		while (now > seen && Interlocked.CompareExchange(ref peak, now, seen) != seen);
		try
		{
			if (Pause > TimeSpan.Zero)
			{
				await Task.Delay(Pause, cancellationToken).ConfigureAwait(false);
			}

			if (string.Equals(address.Host, "www.bruxelles.be", StringComparison.OrdinalIgnoreCase))
			{
				return DocumentReply(address);
			}

			var layer = LayerOf(address);
			var past = replies.Keys.Any(key => string.Equals(key.Layer, layer, StringComparison.Ordinal))
				? new Reply(HttpStatusCode.OK, UpstreamFixtures.Collection(), TimeSpan.Zero)
				: new Reply(HttpStatusCode.NotFound, string.Empty, TimeSpan.Zero);
			var reply = replies.GetValueOrDefault((layer, StartOf(address)), past);
			if (reply.Delay > TimeSpan.Zero)
			{
				await Task.Delay(reply.Delay, cancellationToken).ConfigureAwait(false);
			}

			return new HttpResponseMessage(reply.Status) { Content = new StringContent(reply.Body, Encoding.UTF8, "application/json") };
		}
		finally
		{
			_ = Interlocked.Decrement(ref inFlight);
		}
	}
	#endregion

	#region Private Helpers
	/// <summary>
	/// Answers a request for a City document: the recorded reply with the headers of a file, or 404 for a document not recorded.
	/// </summary>
	/// <param name="address">The address of the document.</param>
	/// <returns>The response.</returns>
	private HttpResponseMessage DocumentReply(Uri address)
	{
		var file = FileOf(address);
		var reply = documents.GetValueOrDefault(file, new Reply(HttpStatusCode.NotFound, string.Empty, TimeSpan.Zero));
		var response = new HttpResponseMessage(reply.Status) { Content = new ByteArrayContent(reply.Bytes ?? Encoding.UTF8.GetBytes(reply.Body)) };
		response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
		response.Headers.TryAddWithoutValidation("ETag", $"\"tag-{file}\"");
		response.Content.Headers.TryAddWithoutValidation("Last-Modified", "Mon, 09 Feb 2026 10:31:20 GMT");
		return response;
	}

	/// <summary>
	/// Reads the file name of a document address.
	/// </summary>
	/// <param name="address">The address.</param>
	/// <returns>The last segment of the path.</returns>
	private static string FileOf(Uri address) => address.Segments[^1];

	/// <summary>
	/// Records a reply.
	/// </summary>
	/// <param name="layer">The layer.</param>
	/// <param name="start">The start index or offset.</param>
	/// <param name="reply">The reply.</param>
	/// <returns>The same handler.</returns>
	private RecordedUpstreamHandler Record(string layer, int start, Reply reply)
	{
		replies[(layer, start)] = reply;
		return this;
	}

	/// <summary>
	/// Names the layer an address asks for.
	/// </summary>
	/// <param name="address">The address.</param>
	/// <returns>The layer name.</returns>
	private static string LayerOf(Uri address)
	{
		var text = address.ToString();
		foreach (var (marker, layer) in Layers)
		{
			if (text.Contains(marker, StringComparison.Ordinal))
			{
				return layer;
			}
		}

		return "unknown";
	}

	/// <summary>
	/// Reads the start index or the offset of an address.
	/// </summary>
	/// <param name="address">The address.</param>
	/// <returns>The start index, or 0 when there is none.</returns>
	private static int StartOf(Uri address)
	{
		var match = StartPattern().Match(address.Query);
		return match.Success ? int.Parse(match.Groups["start"].Value, CultureInfo.InvariantCulture) : 0;
	}

	/// <summary>
	/// Matches the start index or the offset of a query.
	/// </summary>
	/// <returns>The compiled expression.</returns>
	[GeneratedRegex("(?:startIndex|offset)=(?<start>[0-9]+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex StartPattern();
	#endregion

	#region Nested Types
	/// <summary>
	/// Author      : Gihed Annabi
	/// Date        : 12-2026
	/// Purpose     : One recorded reply: a status and body, and a delay before it answers.
	/// </summary>
	/// <param name="Status">The status.</param>
	/// <param name="Body">The body.</param>
	/// <param name="Delay">How long the service takes.</param>
	/// <param name="Bytes">The binary body, which replaces <paramref name="Body"/> when set, or <see langword="null"/>.</param>
	private sealed record Reply(HttpStatusCode Status, string Body, TimeSpan Delay, byte[]? Bytes = null);
	#endregion
}
