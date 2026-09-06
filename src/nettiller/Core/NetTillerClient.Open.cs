// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <content>The open of a session that the caller holds.</content>
internal sealed partial class NetTillerClient : INetTillerDeviceClient
{
	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// The target is resolved and checked before anything is opened, the credentials are looked up, and the filters run around the rest (<see cref="DeviceOperationKind.Open"/>, recorded as one connect operation of the
	/// telemetry). Inside them the client takes a slot (a leased session never takes part in the pool; the idle pooled sessions of the device are closed when they hold the slot and it is refused, see <see cref="AcquireLeaseAsync"/>) with the
	/// lease TTL of the options, opens the session with the connect retry, and enters the privileged mode when it is asked for and the platform has one. A failure at any step releases what the open took, in the order the
	/// one-shot calls release it.
	/// </para>
	/// <para>
	/// The lease that comes out is the only one that stays open. A filter that fails after the continuation returned, or runs it again, leaves a lease behind: the client tracks every lease the continuation made and disposes
	/// all but the one that is returned, so a filter cannot leak a slot. The token of the call ends the open and is not kept by the lease.
	/// </para>
	/// </remarks>
	public Task<DeviceSessionLease> OpenAsync(DeviceTarget target, DeviceOpenOptions? options = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		cancellationToken.ThrowIfCancellationRequested();

		ResolvedDevice device = ResolveAndCheck(target);
		DeviceOperationContext context = CreateContext(DeviceOperationKind.Open, target, device, commandCount: 0);
		return RunOpenAsync(context, target, device, options ?? new DeviceOpenOptions(), cancellationToken);
	}

	private async Task<DeviceSessionLease> RunOpenAsync(DeviceOperationContext context, DeviceTarget target, ResolvedDevice device, DeviceOpenOptions options, CancellationToken cancellationToken)
	{
		DeviceConnectionOptions connection = await _resolver.ResolveConnectionAsync(device, target, cancellationToken).ConfigureAwait(false);

		// A filter may fail after the continuation returned, or run it more than once: every lease the continuation made is tracked so that none but the returned one outlives the call.
		List<DeviceSessionLease> made = [];
		DeviceSessionLease? returned = null;
		try
		{
			returned = await _pipeline.RunAsync<DeviceSessionLease>(
				context,
				async token =>
				{
					DeviceSessionLease lease = await OpenLeaseAsync(context, device, connection, options, token).ConfigureAwait(false);
					lock (made)
					{
						made.Add(lease);
					}

					return lease;
				},
				cancellationToken).ConfigureAwait(false);
			return returned;
		}
		finally
		{
			DeviceSessionLease[] surplus;
			lock (made)
			{
				surplus = [.. made.Where(lease => !ReferenceEquals(lease, returned))];
			}

			foreach (DeviceSessionLease lease in surplus)
			{
				await lease.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <summary>Opens the session of a lease: takes the slot (the idle pooled sessions of the device are closed when they
	/// hold it, see <see cref="AcquireLeaseAsync"/>), connects, enters the privileged mode when asked, and wraps the
	/// result. The session keeps the operation of its opening, with the actor of the opener, until it is
	/// disposed.</summary>
	private async Task<DeviceSessionLease> OpenLeaseAsync(DeviceOperationContext context, ResolvedDevice device, DeviceConnectionOptions connection, DeviceOpenOptions options, CancellationToken cancellationToken)
	{
		(DeviceLease lease, DeviceSession session) = await AcquireAndConnectAsync(context, device, connection, cancellationToken, options.LeaseTtl).ConfigureAwait(false);
		session.BeginOperation(context);
		try
		{
			if (options.Enable && !string.IsNullOrEmpty(connection.PrivilegedModeSecret) && session.SupportsEnableMode)
			{
				_ = await session.EnableAsync(cancellationToken).ConfigureAwait(false);
			}

			LeaseCapabilities capabilities = new(_capabilities, session.DeviceType, device.Transport, session.Transport, new BoundedCloser(connection), new LeaseEvents(_telemetry, _logger, device.DeviceType));
			DeviceSessionLease held = new(session, device.Identity, lease.FenceToken, capabilities, () => ReleaseSlotAsync(lease, device.DeviceType), () => OnLeaseLost(device.DeviceType), lease.LostToken);
			_telemetry.LeaseHeld(device.DeviceType);
			return held;
		}
		catch (Exception ex)
		{
			// The failure of the enable step is judged like the failure of an operation of a one-shot call: the session decides whether its close still logs out.
			session.NoteOperationFailure(ex);
			session.EndOperation(context);
			await ReleaseAsync(lease, session, device.DeviceType).ConfigureAwait(false);
			throw;
		}
	}

	/// <summary>Records that the leased session is closed and releases the slot: the last step of the end of a lease, after the session and its facilities are closed.</summary>
	private async ValueTask ReleaseSlotAsync(DeviceLease lease, string deviceType)
	{
		_telemetry.SessionClosed(deviceType);
		_telemetry.LeaseReleased(deviceType);
		await lease.DisposeAsync().ConfigureAwait(false);
	}

	/// <summary>Records that the coordinator lost a lease that a caller holds; the lease has cut the connection already.</summary>
	private void OnLeaseLost(string deviceType)
	{
		_telemetry.LeaseLost(deviceType);
		if (_logger is not null)
		{
			NetTillerLog.DeviceLeaseLost(_logger, NetTillerTagValues.DeviceType(deviceType));
		}
	}
}
