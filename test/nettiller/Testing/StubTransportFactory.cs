// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A transport factory that opens nothing: it counts the connections that were asked for, remembers the port of each, and fails every one with a connection failure, so a test sees whether a call got as far as the factory.
/// </summary>
/// <param name="name">The name of the factory: the key of the protocol it stands under.</param>
internal sealed class StubTransportFactory(string name) : IDeviceTransportFactory
{
	/// <summary>The message of the failure that every connection ends in.</summary>
	internal const string REACHED = "The stub factory was reached.";

	private readonly Lock _gate = new();

	private readonly List<int> _ports = [];

	/// <inheritdoc/>
	public string Name => name;

	/// <summary>Gets how many connections were asked for.</summary>
	/// <value>The number of calls to <see cref="CreateAsync"/> so far.</value>
	public int Requests
	{
		get
		{
			lock (_gate)
			{
				return _ports.Count;
			}
		}
	}

	/// <summary>Gets the port that each connection was asked for, in order.</summary>
	/// <value>One entry for each call to <see cref="CreateAsync"/> so far.</value>
	public IReadOnlyList<int> Ports
	{
		get
		{
			lock (_gate)
			{
				return [.. _ports];
			}
		}
	}

	/// <inheritdoc/>
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		lock (_gate)
		{
			_ports.Add(request.Port);
		}

		return ValueTask.FromException<IDeviceTransport>(new DeviceConnectionException(REACHED));
	}
}
