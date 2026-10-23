// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A factory of transports that play a Linux shell (or, for the device type <c>cisco_ios</c>, a Cisco IOS console) and keep every transport they made, so a test can read what was written to the device.
/// </summary>
/// <param name="name">The key of the session protocol the factory serves.</param>
/// <param name="time">The fake clock.</param>
internal sealed class RecordingTransportFactory(string name, ManualTimeProvider time) : IDeviceTransportFactory
{
	private readonly Lock _gate = new();

	private readonly List<ScriptedDeviceTransport> _transports = [];

	/// <inheritdoc/>
	public string Name => name;

	/// <summary>Gets the transports that were made, in the order they were made.</summary>
	/// <value>The transports.</value>
	public IReadOnlyList<ScriptedDeviceTransport> Transports
	{
		get
		{
			lock (_gate)
			{
				return [.. _transports];
			}
		}
	}

	/// <summary>Gets every text that was written to any device of the factory.</summary>
	/// <value>The writes, in order.</value>
	public IReadOnlyList<string> Writes => [.. Transports.SelectMany(static transport => transport.Writes)];

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		ScriptedDeviceTransport transport;
		if (string.Equals(request.DeviceType, "cisco_ios", StringComparison.OrdinalIgnoreCase))
		{
			CiscoIosScript cisco = new("router", startPrivileged: true);
			cisco.ShowOutputs["show clock"] = ["12:00:00.000 UTC Mon Nov 17 2025"];
			transport = cisco.Attach(time);
		}
		else
		{
			LinuxShellScript linux = new();
			linux.Outputs["uname -r"] = ["6.8.0-generic"];
			linux.Outputs["uname -a"] = ["Linux lab 6.8.0-generic x86_64"];
			linux.Outputs["hostname"] = ["lab"];
			transport = linux.Attach(time);
		}

		lock (_gate)
		{
			_transports.Add(transport);
		}

		return ValueTask.FromResult<IDeviceTransport>(transport);
	}
}
