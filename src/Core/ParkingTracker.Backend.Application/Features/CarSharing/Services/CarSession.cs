namespace ParkingTracker.Backend.Application.Features.CarSharing.Services;

/// <summary>
/// Author      : Gihed Annabi
/// Date        : 12-2026
/// Purpose     : The hold on one car's session: who may write what, and the gate that is held until it is disposed.
/// </summary>
public sealed class CarSession : IDisposable
{
	#region Fields
	/// <summary>
	/// The entry of the car's gate.
	/// </summary>
	private readonly IDisposable entry;
	#endregion

	#region Constructors
	/// <summary>
	/// Initializes a new instance of the <see cref="CarSession"/> class.
	/// </summary>
	/// <param name="access">The car the caller works on.</param>
	/// <param name="entry">The entry of the car's gate, released on disposal.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public CarSession(CarAccess access, IDisposable entry)
	{
		ArgumentNullException.ThrowIfNull(access);
		ArgumentNullException.ThrowIfNull(entry);
		Access = access;
		this.entry = entry;
	}
	#endregion

	#region Properties
	/// <summary>
	/// Gets the car the caller works on.
	/// </summary>
	public CarAccess Access { get; }
	#endregion

	#region IDisposable Implementation
	/// <inheritdoc />
	public void Dispose()
	{
		entry.Dispose();
	}
	#endregion
}
