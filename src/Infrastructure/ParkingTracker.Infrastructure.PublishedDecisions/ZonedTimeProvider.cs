namespace ParkingTracker.Infrastructure.PublishedDecisions;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : Another clock read in a given time zone. The decision engine checks the validity of a card on the local date,
///              which on the phone is the Brussels date; the server's own zone is UTC.
/// </summary>
public sealed class ZonedTimeProvider : TimeProvider
{
	#region Fields
	/// <summary>
	/// The clock that gives the moment.
	/// </summary>
	private readonly TimeProvider clock;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="ZonedTimeProvider"/> class.
	/// </summary>
	/// <param name="clock">The clock that gives the moment.</param>
	/// <param name="zone">The time zone of the local time.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public ZonedTimeProvider(TimeProvider clock, TimeZoneInfo zone)
	{
		ArgumentNullException.ThrowIfNull(clock);
		ArgumentNullException.ThrowIfNull(zone);
		this.clock = clock;
		LocalTimeZone = zone;
	}
	#endregion

	#region Properties
	/// <inheritdoc />
	public override TimeZoneInfo LocalTimeZone { get; }
	#endregion

	#region Public Methods
	/// <inheritdoc />
	public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
	#endregion
}
