// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>The confirmed commit with a persist token, so that another session confirms or cancels it and a caller that fails leaves it to revert.</content>
internal sealed partial class NetConfClient
{
	private static readonly TimeSpan _defaultConfirmTimeout = TimeSpan.FromSeconds(600);

	/// <inheritdoc/>
	public Task<NetConfResult> ApplyConfirmedAsync(DeviceTarget target, NetConfEditRequest request, TimeSpan? confirmTimeout = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(request);
		TimeSpan timeout = ConfirmTimeout(confirmTimeout ?? _defaultConfirmTimeout);
		if (request.Target != NetConfDatastore.Candidate || request.SaveToStartup)
		{
			throw new DeviceUnsupportedException("A confirmed NETCONF commit changes the candidate datastore and does not save to startup: what is not confirmed yet is not saved.");
		}

		if (request.PersistToken is not null)
		{
			NetConfPersistToken.Validate(request.PersistToken);
		}
		else if (request.ContinuePending)
		{
			throw new ArgumentException("Continuing a pending NETCONF commit needs the persist token of that commit.", nameof(request));
		}

		NetConfEdit edit = NetConfEditBuilder.Prepare(request, Options.MaxMessageBytes);
		string? plan = request.DryRun ? Bounded(NetConfTransaction.Plan(request, Shown(edit, NetConfOperations.APPLY_CONFIRMED), confirmed: true)) : null;
		NetConfCommit commit = new(timeout, request.PersistToken ?? NetConfPersistToken.Create());

		return WriteAsync(
			target,
			NetConfOperations.ApplyChange(request, edit, timeout, plan),
			(scope, session, token) => NetConfTransaction.RunAsync(session, request, edit, commit, scope.NoteWriteSent, scope.Logger, token),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<NetConfResult> ConfirmCommitAsync(DeviceTarget target, string persistId, bool dryRun = false, CancellationToken cancellationToken = default)
	{
		NetConfPersistToken.Validate(persistId);
		return WriteAsync(
			target,
			NetConfOperations.ConfirmCommit(dryRun ? "lock candidate\ncommit\nunlock candidate" : null),
			(scope, session, token) => NetConfTransaction.ConfirmAsync(session, persistId, scope.NoteWriteSent, scope.Logger, token),
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<NetConfResult> CancelCommitAsync(DeviceTarget target, string persistId, bool dryRun = false, CancellationToken cancellationToken = default)
	{
		NetConfPersistToken.Validate(persistId);
		return WriteAsync(
			target,
			NetConfOperations.CancelCommit(dryRun ? "cancel-commit" : null),
			(scope, session, token) => session.CancelCommitAsync(persistId, scope.NoteWriteSent, token),
			cancellationToken);
	}

	/// <summary>Checks a confirm timeout: whole seconds, at least one and at most the option.</summary>
	internal TimeSpan ConfirmTimeout(TimeSpan timeout)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.FromSeconds(1), nameof(timeout));
		ArgumentOutOfRangeException.ThrowIfGreaterThan(timeout, Options.MaxConfirmTimeout, nameof(timeout));
		ArgumentOutOfRangeException.ThrowIfNotEqual(timeout.Ticks % TimeSpan.TicksPerSecond, 0, nameof(timeout));
		return timeout;
	}
}
