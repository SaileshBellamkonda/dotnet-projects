// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="IDeviceLeaseCoordinator"/> whose leases a test can lose: it delegates to another coordinator and gives each lease a lost token that <see cref="Lose"/> cancels, the way a shared coordinator does when a renewal fails.
/// </summary>
/// <param name="inner">The coordinator that decides.</param>
internal sealed class LosableLeaseCoordinator(IDeviceLeaseCoordinator inner) : IDeviceLeaseCoordinator
{
	private readonly Lock _gate = new();

	private readonly List<CancellationTokenSource> _sources = [];

	/// <summary>Gets how many leases were granted.</summary>
	public int Granted
	{
		get
		{
			lock (_gate)
			{
				return _sources.Count;
			}
		}
	}

	/// <summary>Gets or sets whether the next lease is granted already lost.</summary>
	public bool GrantLost { get; set; }

	/// <inheritdoc/>
	public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		DeviceLease lease = await inner.AcquireAsync(request, cancellationToken).ConfigureAwait(false);
		CancellationTokenSource source = new();
		if (GrantLost)
		{
			await source.CancelAsync().ConfigureAwait(false);
		}

		lock (_gate)
		{
			_sources.Add(source);
		}

		return new DeviceLease(lease.Key, lease.Slots, lease.FenceToken, lease.DisposeAsync, source.Token);
	}

	/// <summary>Loses a lease: cancels its lost token.</summary>
	/// <param name="index">The zero-based order in which the lease was granted; the last one by default.</param>
	public void Lose(int index = -1)
	{
		CancellationTokenSource source;
		lock (_gate)
		{
			source = _sources[index < 0 ? _sources.Count - 1 : index];
		}

		source.Cancel();
	}
}

/// <summary>
/// An <see cref="IDeviceTransportFactory"/> that opens scripted Linux devices behind a <see cref="ControlledCloseTransport"/>, so a test can make a close hang and can see that the session aborted the transport; it can also make
/// the connect wait until the test lets it go or the caller cancels.
/// </summary>
/// <param name="time">The fake clock shared with the client.</param>
/// <param name="behavior">What the close of each transport does.</param>
internal sealed class ControlledTransportFactory(ManualTimeProvider time, CloseBehavior behavior = CloseBehavior.Complete) : IDeviceTransportFactory
{
	private readonly Lock _gate = new();

	private readonly List<ControlledCloseTransport> _transports = [];

	/// <inheritdoc/>
	public string Name => TestProtocols.SSH;

	/// <summary>Gets a snapshot of the transports created, in order.</summary>
	public IReadOnlyList<ControlledCloseTransport> Transports
	{
		get
		{
			lock (_gate)
			{
				return [.. _transports];
			}
		}
	}

	/// <summary>Gets or sets a task the connect waits for, before it creates a transport, or <see langword="null"/> for no wait.</summary>
	public Task? ConnectGate { get; set; }

	/// <inheritdoc/>
	public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (ConnectGate is { } gate)
		{
			await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		LinuxShellScript script = new();
		script.Outputs["uname -r"] = ["6.8.0-generic"];
		ControlledCloseTransport transport = new(script.Attach(time), behavior);
		lock (_gate)
		{
			_transports.Add(transport);
		}

		return transport;
	}
}

/// <summary>
/// A facility of the tests that records, in an <see cref="EventLog"/>, when it is disposed.
/// </summary>
/// <param name="log">The log that receives <c>facility:dispose</c>.</param>
internal sealed class LeasedFacility(EventLog log) : IAsyncDisposable
{
	/// <inheritdoc/>
	public ValueTask DisposeAsync()
	{
		log.Add("facility:dispose");
		return ValueTask.CompletedTask;
	}
}
