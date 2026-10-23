// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="IDeviceSessionFactory"/> that opens real <see cref="DeviceSession"/> instances over scripted transports.
/// </summary>
/// <remarks>
/// Every connection creates a transport with <c>transportFactory</c>, then runs the same driver resolution and session
/// preparation as production. Connections are recorded so tests can assert what was requested.
/// </remarks>
/// <param name="transportFactory">Creates the scripted device for one connection.</param>
internal sealed class FakeDeviceSessionFactory(Func<DeviceConnectionOptions, ScriptedDeviceTransport> transportFactory) : IDeviceSessionFactory
{
	private readonly List<DeviceConnectionOptions> _connections = [];

	private readonly List<ScriptedDeviceTransport> _transports = [];

	private Exception? _nextFailure;

	/// <summary>Gets the options of every connection attempt, in order.</summary>
	public IReadOnlyList<DeviceConnectionOptions> Connections => _connections;

	/// <summary>Gets the transports created for successful or failed attempts, in order.</summary>
	public IReadOnlyList<ScriptedDeviceTransport> Transports => _transports;

	/// <summary>Makes the next connection attempt fail with an exception.</summary>
	/// <param name="failure">The exception to throw.</param>
	public void FailNextConnect(Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);
		_nextFailure = failure;
	}

	/// <inheritdoc/>
	public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);
		cancellationToken.ThrowIfCancellationRequested();

		_connections.Add(options);
		if (_nextFailure is { } failure)
		{
			_nextFailure = null;
			throw failure;
		}

		ScriptedDeviceTransport transport = transportFactory(options);
		_transports.Add(transport);
		return await DeviceSession.CreateAsync(transport, options, cancellationToken).ConfigureAwait(false);
	}
}
