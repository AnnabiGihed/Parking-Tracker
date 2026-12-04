namespace ParkingTracker.Persistence.EntityFrameworkCore.Features.Shadow;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : One row of <c>shadow.comparisons</c>: the answers of the phone's engine on the live upstream services and of the same
///              engine on the published data of the server, for one sample point and one card, with the class the comparison got. It is a
///              plain row without behaviour, written once by the shadow host and read by the owner's report query; the table is
///              dropped when the shadow comparison is removed in S7.
/// </summary>
public sealed class ShadowComparison
{
	#region Properties
	/// <summary>
	/// Gets or sets the identifier of the row.
	/// </summary>
	public Guid Id { get; set; }

	/// <summary>
	/// Gets or sets the moment of the run, in UTC; every row of one run has the same value.
	/// </summary>
	public DateTime RunAtUtc { get; set; }

	/// <summary>
	/// Gets or sets the identifier of the sample point.
	/// </summary>
	public string PointId { get; set; } = default!;

	/// <summary>
	/// Gets or sets the card used: <c>none</c>, <c>bruxelles:&lt;sector&gt;</c> or <c>ixelles</c>.
	/// </summary>
	public string Card { get; set; } = default!;

	/// <summary>
	/// Gets or sets the class of the comparison: Same, Lag, NotComparable or Different.
	/// </summary>
	public string Class { get; set; } = default!;

	/// <summary>
	/// Gets or sets the verdict of the engine on upstream.
	/// </summary>
	public string UpstreamVerdict { get; set; } = default!;

	/// <summary>
	/// Gets or sets the verdict of the engine on the server data.
	/// </summary>
	public string ServerVerdict { get; set; } = default!;

	/// <summary>
	/// Gets or sets the detail text of the upstream answer.
	/// </summary>
	public string UpstreamDetail { get; set; } = default!;

	/// <summary>
	/// Gets or sets the detail text of the server answer.
	/// </summary>
	public string ServerDetail { get; set; } = default!;

	/// <summary>
	/// Gets or sets the notes of the upstream answer, one per line.
	/// </summary>
	public string UpstreamNotes { get; set; } = default!;

	/// <summary>
	/// Gets or sets the notes of the server answer, one per line.
	/// </summary>
	public string ServerNotes { get; set; } = default!;

	/// <summary>
	/// Gets or sets the identifier of the zone surface of the upstream answer, or <see langword="null"/> for none.
	/// </summary>
	public string? UpstreamZoneId { get; set; }

	/// <summary>
	/// Gets or sets the identifier of the zone surface of the server answer, or <see langword="null"/> for none.
	/// </summary>
	public string? ServerZoneId { get; set; }

	/// <summary>
	/// Gets or sets the tariff of the upstream answer, or <see langword="null"/> for none.
	/// </summary>
	public string? UpstreamTariff { get; set; }

	/// <summary>
	/// Gets or sets the tariff of the server answer, or <see langword="null"/> for none.
	/// </summary>
	public string? ServerTariff { get; set; }

	/// <summary>
	/// Gets or sets the oldest moment, in UTC, at which a dataset the server answer read was verified against upstream, or
	/// <see langword="null"/> when the answer did not come from datasets.
	/// </summary>
	public DateTime? ServerVerifiedAtUtc { get; set; }
	#endregion
}
