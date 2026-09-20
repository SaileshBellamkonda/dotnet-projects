// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The transport factory of the fake-device protocol: it opens a connection to the <see cref="InMemoryDevice"/> of the host that the call names, on the manual clock of the container.
/// </summary>
/// <remarks>
/// <para>
/// The device of a host is the one the <see cref="InMemoryDevices"/> directory of the container holds for it (created on the first connection), so a test that asks the directory sees the device that the session talked to. The connection is recorded on the device
/// with the port that the call resolved. The driver that serves the session is the one the client resolves for the device type of the call from the registry of the container, and the protocol is accepted for it by login style like any other protocol; the factory knows
/// no driver and no platform.
/// </para>
/// <para>
/// The device runs on a <see cref="ManualTimeProvider"/>: the clock that the factory is given with the request (the <see cref="TimeProvider"/> of the container) must be one, because the device advances it while the session waits. A connection without a shell (a file transfer) is
/// refused: the descriptor of the protocol says so, and the client refuses before it asks the factory, so this is the answer to a caller that reaches the factory directly.
/// </para>
/// </remarks>
/// <param name="devices">The directory that holds the device of each host.</param>
internal sealed class FakeDeviceTransportFactory(InMemoryDevices devices) : IDeviceTransportFactory
{
	/// <summary>The message of the refusal of a connection that asks for no shell.</summary>
	internal const string NO_SHELL_MESSAGE = "The fake device serves no connection without a shell: file transfer is not available over the fake-device protocol.";

	/// <summary>The message of the refusal of a request whose clock is not a manual clock.</summary>
	internal const string NO_MANUAL_CLOCK_MESSAGE = "The fake device needs a ManualTimeProvider as the TimeProvider of the container.";

	/// <inheritdoc/>
	public string Name => FakeDeviceProtocol.KEY;

	/// <inheritdoc/>
	/// <exception cref="DeviceUnsupportedException">The request asks for a connection without a shell, or its clock is not a <see cref="ManualTimeProvider"/>; nothing was opened and the message is fixed.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled<IDeviceTransport>(cancellationToken);
		}

		if (!request.OpenShell)
		{
			return ValueTask.FromException<IDeviceTransport>(new DeviceUnsupportedException(NO_SHELL_MESSAGE));
		}

		if (request.TimeProvider is not ManualTimeProvider clock)
		{
			return ValueTask.FromException<IDeviceTransport>(new DeviceUnsupportedException(NO_MANUAL_CLOCK_MESSAGE));
		}

		return ValueTask.FromResult<IDeviceTransport>(devices.For(request.Host).Open(clock, request.Port));
	}
}
