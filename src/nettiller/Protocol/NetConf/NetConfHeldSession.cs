// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A held session: one lease, and each call a governed operation of its own.</summary>
/// <param name="client">The client that opened it.</param>
/// <param name="runner">The runner of the client.</param>
/// <param name="lease">The lease, which the session owns.</param>
internal sealed class NetConfHeldSession(NetConfClient client, IDeviceOperationRunner runner, DeviceEndpointLease lease) : INetConfSession
{
	/// <inheritdoc/>
	public NetConfCapabilities Capabilities { get; } = lease.Connection<NetConfConnection>().Session.Capabilities;

	/// <inheritdoc/>
	public Task<NetConfResult> GetAsync(NetConfFilter? filter = null, CancellationToken cancellationToken = default)
	{
		client.Check(filter);
		return RunAsync(NetConfOperations.Get(filter), (session, token) => session.GetAsync(filter, token), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<NetConfResult> GetConfigAsync(NetConfDatastore source, NetConfFilter? filter = null, CancellationToken cancellationToken = default)
	{
		client.Check(filter);
		return RunAsync(NetConfOperations.GetConfig(source, filter), (session, token) => session.GetConfigAsync(source, filter, token), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<NetConfResult> LockAsync(NetConfDatastore datastore, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> UnlockAsync(NetConfDatastore datastore, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> EditConfigAsync(NetConfEditRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> ValidateAsync(NetConfDatastore source, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> CommitAsync(TimeSpan? confirmTimeout = null, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<NetConfResult> DiscardChangesAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => lease.DisposeAsync();

	private async Task<NetConfResult> RunAsync(DeviceOperationSpec spec, Func<NetConfSession, CancellationToken, Task<NetConfResult>> work, CancellationToken cancellationToken)
	{
		DeviceOperationOutcome<NetConfResult> outcome = await runner.RunAsync(
			lease,
			spec,
			async (scope, token) => await work(scope.Connection<NetConfConnection>().Session, token).ConfigureAwait(false),
			cancellationToken).ConfigureAwait(false);

		return outcome.Value!;
	}
}
