// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// A driver of no platform of its own that lets a test run an operation against the context of an open session. The static entry point that runs an operation is protected in the base class of the drivers, and the test project is not granted the
/// internals of NetTiller.Core, so a subclass is the one way a test can hand the internal members of the Fortinet driver a context.
/// </summary>
/// <remarks>The class holds no state and is never registered or resolved: it only calls the protected static member of its base class.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The class is a holder of one static entry point that reaches a protected static member of its base class; no instance is ever made.")]
internal sealed class SessionContextBridge : DeviceDriver
{
	private SessionContextBridge()
		: base(FortinetPlatform.Descriptor)
	{
	}

	/// <summary>Runs an operation against the context of a session, under the rules the session applies to a driver that reads and navigates.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="session">The open session.</param>
	/// <param name="operation">The operation, which gets the context of the session.</param>
	/// <param name="cancellationToken">The token.</param>
	/// <returns>A task that returns the result of the operation.</returns>
	public static Task<T> RunAsync<T>(DeviceSession session, Func<DriverContext, CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken) =>
		RunDriverAsync(session, operation, cancellationToken);
}
