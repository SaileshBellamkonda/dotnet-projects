// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// A change as one transaction on one session: lock, edit, check, commit and unlock (RFC 6241 sections 7.2, 7.5, 8.3, 8.4 and 8.6). On a running-only device: lock, edit, unlock.
/// </summary>
/// <remarks>
/// A step that the device refuses is followed by <c>discard-changes</c> and <c>unlock</c>. A session that broke is sent nothing more: the server releases the lock and drops the candidate changes when it ends. From the commit
/// on, a failure without a reply leaves the outcome unknown.
/// </remarks>
internal static class NetConfTransaction
{
	internal static async Task<NetConfResult> RunAsync(
		NetConfSession session, NetConfEditRequest request, NetConfEdit edit, NetConfCommit? confirmed, Action writing, ILogger logger, CancellationToken cancellationToken = default)
	{
		// Everything is checked before the lock, so a refusal costs nothing.
		NetConfCapabilityGate.RequireEdit(session.Capabilities, request);
		if (confirmed is not null)
		{
			NetConfCapabilityGate.RequireConfirmedCommit(session.Capabilities);
		}

		bool candidate = request.Target == NetConfDatastore.Candidate;
		if (!candidate)
		{
			request = request with
			{
				ErrorOption = request.ErrorOption ?? (session.Capabilities.SupportsRollbackOnError ? NetConfErrorOption.RollbackOnError : null),
				TestOption = request.TestOption ?? (request.Validate ? NetConfTestOption.TestThenSet : null),
			};
		}

		List<NetConfRpcError> warnings = [.. (await session.LockAsync(request.Target, writing: null, cancellationToken).ConfigureAwait(false)).Errors];
		try
		{
			bool continued = false;
			try
			{
				warnings.AddRange((await session.EditConfigAsync(request, edit, writing, cancellationToken).ConfigureAwait(false)).Errors);
			}
			catch (DeviceConfigException ex) when (CanContinue(request, confirmed, session) && ex.GetNetConfErrors().Any(static error => error.Tag is "data-exists" or "data-missing"))
			{
				// The candidate already holds what a pending commit applied, so only the follow-up is left to send.
				_ = await session.DiscardChangesAsync(writing: null, cancellationToken).ConfigureAwait(false);
				if (!await TryContinueAsync(session, confirmed!.Value, warnings, writing, cancellationToken).ConfigureAwait(false))
				{
					throw;
				}

				continued = true;
			}

			if (candidate && !continued)
			{
				if (request.Validate)
				{
					warnings.AddRange((await session.ValidateAsync(NetConfDatastore.Candidate, cancellationToken).ConfigureAwait(false)).Errors);
				}

				try
				{
					warnings.AddRange((await CommitAsync(session, confirmed ?? default, writing, cancellationToken).ConfigureAwait(false)).Errors);
				}
				catch (DeviceConfigException) when (CanContinue(request, confirmed, session))
				{
					if (!await TryContinueAsync(session, confirmed!.Value, warnings, writing, cancellationToken).ConfigureAwait(false))
					{
						throw;
					}
				}
			}
		}
		catch (NetTillerException) when (!session.IsBroken)
		{
			await CleanUpAsync(session, request.Target, discard: candidate, logger).ConfigureAwait(false);
			throw;
		}

		await ReleaseAsync(session, request.Target, warnings, logger).ConfigureAwait(false);
		if (request.SaveToStartup)
		{
			await SaveAsync(session, writing, warnings, cancellationToken).ConfigureAwait(false);
		}

		return new() { Errors = warnings, PersistId = confirmed?.Persist };
	}

	/// <summary>Confirms a persisted commit from a session of its own, with the candidate locked, because the commit takes what the candidate holds.</summary>
	internal static async Task<NetConfResult> ConfirmAsync(NetConfSession session, string persistId, Action writing, ILogger logger, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireConfirmedCommit(session.Capabilities);
		List<NetConfRpcError> warnings = [.. (await session.LockAsync(NetConfDatastore.Candidate, writing: null, cancellationToken).ConfigureAwait(false)).Errors];
		try
		{
			warnings.AddRange((await CommitAsync(session, new(PersistId: persistId), writing, cancellationToken).ConfigureAwait(false)).Errors);
		}
		catch (NetTillerException) when (!session.IsBroken)
		{
			await CleanUpAsync(session, NetConfDatastore.Candidate, discard: false, logger).ConfigureAwait(false);
			throw;
		}

		await ReleaseAsync(session, NetConfDatastore.Candidate, warnings, logger).ConfigureAwait(false);
		return new() { Errors = warnings };
	}

	/// <summary>The steps of a change, for a dry run.</summary>
	internal static string Plan(NetConfEditRequest request, string body, bool confirmed)
	{
		string target = request.Target.ElementName();
		List<string> steps = [$"lock {target}", $"edit-config {target} {body}"];
		if (request.Target == NetConfDatastore.Candidate)
		{
			if (request.Validate)
			{
				steps.Add("validate candidate");
			}

			steps.Add(confirmed ? "commit confirmed" : "commit");
		}

		steps.Add($"unlock {target}");
		if (request.SaveToStartup)
		{
			steps.Add("copy-config running startup");
		}

		return string.Join('\n', steps);
	}

	private static bool CanContinue(NetConfEditRequest request, NetConfCommit? confirmed, NetConfSession session) => request.ContinuePending && confirmed is not null && !session.IsBroken;

	// A follow-up names the pending commit with persist-id and keeps its token; a device with no commit under that token refuses it.
	private static async Task<bool> TryContinueAsync(NetConfSession session, NetConfCommit confirmed, List<NetConfRpcError> warnings, Action writing, CancellationToken cancellationToken)
	{
		try
		{
			NetConfCommit followUp = new(confirmed.ConfirmTimeout, PersistId: confirmed.Persist);
			warnings.AddRange((await CommitAsync(session, followUp, writing, cancellationToken).ConfigureAwait(false)).Errors);
			return true;
		}
		catch (DeviceConfigException) when (!session.IsBroken)
		{
			return false;
		}
	}

	// Without a reply to the commit nothing says whether the device applied it, whatever ended the wait, a cancellation included.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Every way to lose the reply becomes the same failure.")]
	private static async Task<NetConfResult> CommitAsync(NetConfSession session, NetConfCommit commit, Action writing, CancellationToken cancellationToken)
	{
		try
		{
			return await session.CommitAsync(commit, writing, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (session.IsBroken && ex is not OutOfMemoryException)
		{
			DeviceCommitOutcomeUnknownException unknown = new(
				"The NETCONF commit was sent and no usable reply came, so the state of the device is not known. An unconfirmed commit is reverted by the device at its timeout.", ex);
			if ((commit.Persist ?? commit.PersistId) is { } token)
			{
				NetConfExceptionExtensions.KeepPersistId(unknown, token);
			}

			throw unknown;
		}
	}

	private static async Task CleanUpAsync(NetConfSession session, NetConfDatastore target, bool discard, ILogger logger)
	{
		try
		{
			// The caller's token is not used: the cleanup has the bound of each request and has to run after a cancellation too.
			if (discard)
			{
				_ = await session.DiscardChangesAsync(writing: null, CancellationToken.None).ConfigureAwait(false);
			}

			_ = await session.UnlockAsync(target, writing: null, CancellationToken.None).ConfigureAwait(false);
		}
		catch (NetTillerException)
		{
			NetConfLog.CleanupFailed(logger);
			await session.CloseAsync().ConfigureAwait(false);
		}
	}

	// The change has taken effect, so a lock that stays is a warning and ends with the session.
	private static async Task ReleaseAsync(NetConfSession session, NetConfDatastore target, List<NetConfRpcError> warnings, ILogger logger)
	{
		try
		{
			warnings.AddRange((await session.UnlockAsync(target, writing: null, CancellationToken.None).ConfigureAwait(false)).Errors);
		}
		catch (NetTillerException)
		{
			NetConfLog.CleanupFailed(logger);
			warnings.Add(new() { Tag = "operation-failed", Severity = NetConfErrorSeverity.Warning, Message = "The lock could not be released; the session was closed." });
			await session.CloseAsync().ConfigureAwait(false);
		}
	}

	private static async Task SaveAsync(NetConfSession session, Action writing, List<NetConfRpcError> warnings, CancellationToken cancellationToken)
	{
		try
		{
			warnings.AddRange((await session.CopyConfigAsync(NetConfDatastore.Running, NetConfDatastore.Startup, writing, cancellationToken).ConfigureAwait(false)).Errors);
		}
		catch (NetTillerException ex)
		{
			NetTillerException failure = new("The change was committed, but the running configuration was not saved to startup.", ex)
			{
				FailureKind = ex.FailureKind,
				IsRetriable = false,
				DeviceStateImpact = DeviceStateImpact.Changed,
			};
			NetConfExceptionExtensions.Keep(failure, ex.GetNetConfErrors());
			throw failure;
		}
	}
}
