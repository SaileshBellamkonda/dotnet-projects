// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="IDeviceTransportFactory"/> that opens scripted Linux devices and remembers every request it served, so a test can assert what the client asked the transport layer for.
/// </summary>
/// <remarks>
/// Every connection creates a new <see cref="LinuxShellScript"/> (customized by <see cref="ConfigureLinux"/>), attaches it to the fake clock and hands the transport to the caller. When
/// <see cref="Details"/> is set the transport also tells what it learned about the device, like the SSH transport does. The creation and the disposal of a transport are written to the
/// <see cref="EventLog"/> when there is one.
/// </remarks>
/// <param name="name">The transport name the factory serves.</param>
/// <param name="time">The fake clock shared with the client.</param>
/// <param name="events">The log that receives <c>transport:create</c> and <c>transport:dispose</c>, or <see langword="null"/>.</param>
internal sealed class ScriptedTransportFactory(string name, ManualTimeProvider time, EventLog? events = null) : IDeviceTransportFactory
{
	private readonly Lock _gate = new();

	private readonly List<DeviceTransportRequest> _requests = [];

	private readonly List<ScriptedDeviceTransport> _transports = [];

	private readonly List<LinuxShellScript> _scripts = [];

	private Exception? _nextFailure;

	private int _failuresLeft;

	/// <inheritdoc/>
	public string Name => name;

	/// <summary>Gets a snapshot of the requests, in order (also the ones that failed).</summary>
	public IReadOnlyList<DeviceTransportRequest> Requests
	{
		get
		{
			lock (_gate)
			{
				return [.. _requests];
			}
		}
	}

	/// <summary>Gets a snapshot of the transports created, in order.</summary>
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

	/// <summary>Gets a snapshot of the scripted Linux devices behind the transports, in order.</summary>
	public IReadOnlyList<LinuxShellScript> Scripts
	{
		get
		{
			lock (_gate)
			{
				return [.. _scripts];
			}
		}
	}

	/// <summary>Gets or sets a hook that customizes every new Linux device before its transport is attached.</summary>
	public Action<LinuxShellScript>? ConfigureLinux { get; set; }

	/// <summary>Gets or sets what the transports tell about the device; <see langword="null"/> makes them plain transports without details.</summary>
	public DeviceConnectionDetails? Details { get; set; }

	/// <summary>Makes the next requests fail with an exception.</summary>
	/// <param name="failure">The exception to throw.</param>
	/// <param name="times">How many requests fail with it, one after the other.</param>
	public void FailNext(Exception failure, int times = 1)
	{
		ArgumentNullException.ThrowIfNull(failure);

		lock (_gate)
		{
			_nextFailure = failure;
			_failuresLeft = times;
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
	public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_gate)
		{
			_requests.Add(request);
			if (_nextFailure is { } failure)
			{
				if (--_failuresLeft <= 0)
				{
					_nextFailure = null;
				}

				throw failure;
			}
		}

		LinuxShellScript script = new();
		ConfigureLinux?.Invoke(script);
		ScriptedDeviceTransport transport = script.Attach(time);
		lock (_gate)
		{
			_transports.Add(transport);
			_scripts.Add(script);
		}

		events?.Add("transport:create");
		Action<string>? record = events is null ? null : events.Add;
		return ValueTask.FromResult<IDeviceTransport>(Details is null ? new DisposalReportingTransport(transport, record) : new DetailedDisposalReportingTransport(transport, record, Details));
	}
}

/// <summary>
/// A transport that delegates to a <see cref="ScriptedDeviceTransport"/> and reports its disposal.
/// </summary>
/// <param name="inner">The scripted device.</param>
/// <param name="record">Receives <c>transport:dispose</c>, or <see langword="null"/>.</param>
internal class DisposalReportingTransport(ScriptedDeviceTransport inner, Action<string>? record) : IDeviceTransport
{
	/// <inheritdoc/>
	public bool IsAlive => inner.IsAlive;

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => inner.WriteAsync(data, cancellationToken);

	/// <inheritdoc/>
	public string ReadAvailable() => inner.ReadAvailable();

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => inner.WaitForDataAsync(timeout, cancellationToken);

	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		record?.Invoke("transport:dispose");
		return inner.DisposeAsync();
	}
}

/// <summary>
/// A <see cref="DisposalReportingTransport"/> that also tells what it learned about the device while it connected, like the SSH transport.
/// </summary>
/// <param name="inner">The scripted device.</param>
/// <param name="record">Receives <c>transport:dispose</c>, or <see langword="null"/>.</param>
/// <param name="details">What the transport tells.</param>
internal sealed class DetailedDisposalReportingTransport(ScriptedDeviceTransport inner, Action<string>? record, DeviceConnectionDetails details) : DisposalReportingTransport(inner, record), IDeviceConnectionDetailsSource
{
	/// <inheritdoc/>
	public DeviceConnectionDetails ConnectionDetails => details;
}
