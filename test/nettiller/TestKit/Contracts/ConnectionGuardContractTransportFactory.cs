// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <summary>
/// The transport factory of the client that the connection guard scenarios build: it opens a scripted device for every request, remembers every request, and can fail a connect or hold it open.
/// </summary>
/// <remarks>
/// <para>
/// The device is a Linux shell, or a Cisco IOS device in privileged mode when the request names the platform <c>cisco_ios</c>. Both run on the fake clock of the client. A request that is counted here reached the transport
/// layer, so a scenario that must prove that a refusal opened nothing reads <see cref="Requests"/>.
/// </para>
/// <para>
/// A hold is a function that the factory awaits before it opens the device: the scenario makes a connect wait for another call, or for its own cancellation, with a handshake, and never with a delay.
/// </para>
/// </remarks>
/// <param name="time">The fake clock the scripted devices run on.</param>
internal sealed class ConnectionGuardContractTransportFactory(ManualTimeProvider time) : IDeviceTransportFactory
{
	private readonly Lock _gate = new();

	private readonly List<DeviceTransportRequest> _requests = [];

	private readonly List<ScriptedDeviceTransport> _transports = [];

	private readonly Dictionary<string, (Func<Exception> Make, int Left)> _failures = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	public string Name => TestProtocols.SSH;

	/// <summary>Gets or sets the function that every connect awaits before the device is opened; <see langword="null"/> opens it at once.</summary>
	/// <value>The hold. It receives the request and the token of the connect.</value>
	internal Func<DeviceTransportRequest, CancellationToken, Task>? Hold { get; set; }

	/// <summary>Gets a snapshot of the requests that reached the factory, in order, the ones that failed included.</summary>
	/// <value>The requests.</value>
	internal IReadOnlyList<DeviceTransportRequest> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	/// <summary>Gets a snapshot of the devices that were opened, in order.</summary>
	/// <value>The scripted transports.</value>
	internal IReadOnlyList<ScriptedDeviceTransport> Transports
	{
		get
		{
			lock (_gate)
			{
				return [.. _transports];
			}
		}
	}

	/// <summary>Makes the next connects to a host fail.</summary>
	/// <param name="host">The host the failure is for.</param>
	/// <param name="failure">Creates the exception of each failed connect.</param>
	/// <param name="times">How many connects fail, one after the other.</param>
	internal void FailNext(string host, Func<Exception> failure, int times)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);
		ArgumentNullException.ThrowIfNull(failure);

		lock (_gate)
		{
			_failures[host] = (failure, times);
		}
	}

	/// <summary>Forgets the failures that are still planned for a host.</summary>
	/// <param name="host">The host.</param>
	internal void ClearFailures(string host)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(host);

		lock (_gate)
		{
			_ = _failures.Remove(host);
		}
	}

	/// <inheritdoc/>
	public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		Func<Exception>? failure = null;
		lock (_gate)
		{
			_requests.Add(request);
			if (_failures.TryGetValue(request.Host, out (Func<Exception> Make, int Left) planned) && planned.Left > 0)
			{
				_failures[request.Host] = (planned.Make, planned.Left - 1);
				failure = planned.Make;
			}
		}

		if (failure is not null)
		{
			throw failure();
		}

		if (Hold is { } hold)
		{
			await hold(request, cancellationToken).ConfigureAwait(false);
		}

		if (!request.OpenShell)
		{
			throw new NotSupportedException("The scripted device has no connection without a shell.");
		}

		ScriptedDeviceTransport transport = string.Equals(request.DeviceType, "cisco_ios", StringComparison.Ordinal) ? OpenIos() : OpenLinux();
		lock (_gate)
		{
			_transports.Add(transport);
		}

		return transport;
	}

	private ScriptedDeviceTransport OpenLinux()
	{
		LinuxShellScript script = new();
		script.Outputs["uname -r"] = ["6.8.0-generic"];
		return script.Attach(time);
	}

	private ScriptedDeviceTransport OpenIos() => new CiscoIosScript(startPrivileged: true).Attach(time);
}
