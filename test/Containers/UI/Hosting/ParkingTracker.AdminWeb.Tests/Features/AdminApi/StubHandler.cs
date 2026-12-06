using System.Net;

namespace ParkingTracker.AdminWeb.Tests.Features.AdminApi;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The network end of an API client in a test: it records every request it receives and answers each from a function,
///              so a test can say what the API answers and read what the client sent.
/// </summary>
public sealed class StubHandler : HttpMessageHandler
{
	#region Fields
	/// <summary>
	/// Gives the answer for the request that arrived.
	/// </summary>
	private readonly Func<HttpRequestMessage, int, HttpResponseMessage> answer;

	/// <summary>
	/// The requests received, as method, address, headers and body text.
	/// </summary>
	private readonly List<ReceivedRequest> received = [];
	#endregion

	#region Properties
	/// <summary>
	/// Gets the requests received so far.
	/// </summary>
	public IReadOnlyList<ReceivedRequest> Received => received;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="StubHandler"/> class.
	/// </summary>
	/// <param name="answer">Gives the answer for a request and its position in the sequence, starting at 1.</param>
	public StubHandler(Func<HttpRequestMessage, int, HttpResponseMessage> answer)
	{
		this.answer = answer;
	}
	#endregion

	#region Public Methods
	/// <summary>
	/// Creates a handler that answers every request with the status code.
	/// </summary>
	/// <param name="status">The status code of every answer.</param>
	/// <returns>The handler.</returns>
	public static StubHandler Always(HttpStatusCode status) => new((_, _) => new HttpResponseMessage(status));
	#endregion

	#region Protected Methods
	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		received.Add(new ReceivedRequest(request.Method, request.RequestUri!, request.Headers.ToDictionary(header => header.Key, header => string.Join(',', header.Value), StringComparer.OrdinalIgnoreCase), body));
		return answer(request, received.Count);
	}
	#endregion
}
