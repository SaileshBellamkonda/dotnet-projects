// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A transport factory that notes the port of every request and then hands the request to the factory it stands in front of, so a test sees on which port a session was opened over a real factory.
/// </summary>
/// <param name="inner">The factory that opens the connections.</param>
internal sealed class PortProbeFactory(IDeviceTransportFactory inner) : IDeviceTransportFactory
{
	private readonly Lock _gate = new();

	private readonly List<int> _ports = [];

	/// <inheritdoc/>
	public string Name => inner.Name;

	/// <summary>Gets the port that each connection was asked for, in order.</summary>
	/// <value>One entry for each call to <see cref="CreateAsync"/> so far.</value>
	internal IReadOnlyList<int> Ports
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

		return inner.CreateAsync(request, cancellationToken);
	}
}
