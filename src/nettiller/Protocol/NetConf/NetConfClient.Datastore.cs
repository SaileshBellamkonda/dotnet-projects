// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>The one-shot datastore and session operations.</content>
internal sealed partial class NetConfClient
{
	/// <inheritdoc/>
	public Task<NetConfResult> DiscardChangesAsync(DeviceTarget target, bool dryRun = false, CancellationToken cancellationToken = default) =>
		WriteAsync(
			target,
			NetConfOperations.DiscardChanges(dryRun ? "discard-changes candidate" : null),
			static (scope, session, token) => session.DiscardChangesAsync(scope.NoteWriteSent, token),
			cancellationToken);

	/// <inheritdoc/>
	public Task<NetConfResult> CopyConfigAsync(DeviceTarget target, NetConfDatastore source, NetConfDatastore destination, bool dryRun = false, CancellationToken cancellationToken = default) =>
		WriteAsync(
			target,
			NetConfOperations.CopyConfig(source, destination, dryRun ? $"copy-config {source.ElementName()} {destination.ElementName()}" : null),
			(scope, session, token) => session.CopyConfigAsync(source, destination, scope.NoteWriteSent, token),
			cancellationToken);

	/// <inheritdoc/>
	public Task<NetConfResult> DeleteConfigAsync(DeviceTarget target, bool dryRun = false, CancellationToken cancellationToken = default) =>
		WriteAsync(
			target,
			NetConfOperations.DeleteConfig(dryRun ? "delete-config startup" : null),
			static (scope, session, token) => session.DeleteConfigAsync(scope.NoteWriteSent, token),
			cancellationToken);

	/// <inheritdoc/>
	public Task<NetConfResult> ValidateAsync(DeviceTarget target, NetConfDatastore source, bool dryRun = false, CancellationToken cancellationToken = default) =>
		WriteAsync(
			target,
			NetConfOperations.Validate(source, dryRun ? $"validate {source.ElementName()}" : null),
			(_, session, token) => session.ValidateAsync(source, token),
			cancellationToken);

	/// <inheritdoc/>
	public Task<NetConfResult> KillSessionAsync(DeviceTarget target, uint sessionId, bool dryRun = false, CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfZero(sessionId);
		return WriteAsync(
			target,
			dryRun ? NetConfOperations.KillSession() with { DryRun = true, PlannedText = "kill-session" } : NetConfOperations.KillSession(),
			(scope, session, token) => session.KillSessionAsync(sessionId, scope.NoteWriteSent, token),
			cancellationToken);
	}
}
