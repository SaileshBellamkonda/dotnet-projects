// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>A held session: one lease, and each call a governed operation of its own.</summary>
/// <param name="client">The client that opened it.</param>
/// <param name="runner">The runner of the client.</param>
/// <param name="lease">The lease, which the session owns.</param>
internal sealed class NetConfHeldSession(NetConfClient client, IDeviceOperationRunner runner, DeviceEndpointLease lease) : INetConfSession
{
	// One transcript serves the whole lease, so the hello is recorded in it once.
	private readonly StrongBox<bool> _helloRecorded = new();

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
	public Task<NetConfResult> LockAsync(NetConfDatastore datastore, CancellationToken cancellationToken = default) =>
		WriteAsync(NetConfOperations.Lock(datastore), (scope, session, token) => session.LockAsync(datastore, scope.NoteWriteSent, token), cancellationToken);

	/// <inheritdoc/>
	public Task<NetConfResult> UnlockAsync(NetConfDatastore datastore, CancellationToken cancellationToken = default) =>
		WriteAsync(
			NetConfOperations.Unlock(datastore),
			async (scope, session, token) =>
			{
				bool held = session.Locks.Held.Contains(datastore);
				try
				{
					return await session.UnlockAsync(datastore, scope.NoteWriteSent, token).ConfigureAwait(false);
				}
				catch (NetTillerException) when (held)
				{
					// The lock cannot be released, so the session goes, and the lock with it.
					NetConfLog.CleanupFailed(scope.Logger);
					await session.CloseAsync().ConfigureAwait(false);
					throw;
				}
			},
			cancellationToken);

	/// <inheritdoc/>
	public Task<NetConfResult> EditConfigAsync(NetConfEditRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		if (request.Validate || request.SaveToStartup)
		{
			throw new DeviceUnsupportedException("Validate and SaveToStartup belong to a whole change (ApplyChangeAsync); a held session calls ValidateAsync itself.");
		}

		NetConfEdit edit = client.Prepare(request);
		string? plan = request.DryRun ? NetConfClient.Bounded($"edit-config {request.Target.ElementName()} {client.Shown(edit, NetConfOperations.EDIT_CONFIG)}") : null;
		return WriteAsync(NetConfOperations.EditConfig(request, edit, plan), (scope, session, token) => session.EditConfigAsync(request, edit, scope.NoteWriteSent, token), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<NetConfResult> ValidateAsync(NetConfDatastore source, CancellationToken cancellationToken = default) =>
		WriteAsync(NetConfOperations.Validate(source, plan: null), (_, session, token) => session.ValidateAsync(source, token), cancellationToken);

	/// <inheritdoc/>
	public Task<NetConfResult> CommitAsync(TimeSpan? confirmTimeout = null, CancellationToken cancellationToken = default)
	{
		// Without persist the confirmation belongs to this session, and the device reverts when it ends before one.
		NetConfCommit commit = new(confirmTimeout is { } timeout ? client.ConfirmTimeout(timeout) : null);
		return WriteAsync(NetConfOperations.Commit(confirmTimeout), (scope, session, token) => session.CommitAsync(commit, scope.NoteWriteSent, token), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<NetConfResult> DiscardChangesAsync(CancellationToken cancellationToken = default) =>
		WriteAsync(NetConfOperations.DiscardChanges(plan: null), static (scope, session, token) => session.DiscardChangesAsync(scope.NoteWriteSent, token), cancellationToken);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => lease.DisposeAsync();

	private async Task<NetConfResult> WriteAsync(
		DeviceOperationSpec spec, Func<DeviceOperationScope, NetConfSession, CancellationToken, Task<NetConfResult>> work, CancellationToken cancellationToken)
	{
		DeviceOperationOutcome<NetConfResult> outcome = await runner.RunAsync(
			lease,
			spec,
			async (scope, token) =>
			{
				using NetConfTranscriptRecorder.Recording recording = NetConfTranscriptRecorder.Use(scope, _helloRecorded);
				return await work(scope, scope.Connection<NetConfConnection>().Session, token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);

		return outcome.Executed ? outcome.Value! : new() { PlannedText = outcome.PlannedText };
	}

	private async Task<NetConfResult> RunAsync(DeviceOperationSpec spec, Func<NetConfSession, CancellationToken, Task<NetConfResult>> work, CancellationToken cancellationToken)
	{
		DeviceOperationOutcome<NetConfResult> outcome = await runner.RunAsync(
			lease,
			spec,
			async (scope, token) =>
			{
				using NetConfTranscriptRecorder.Recording recording = NetConfTranscriptRecorder.Use(scope, _helloRecorded);
				return await work(scope.Connection<NetConfConnection>().Session, token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);

		return outcome.Value!;
	}
}
