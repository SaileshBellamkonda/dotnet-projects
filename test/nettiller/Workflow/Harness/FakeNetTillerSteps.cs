// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Planning;

namespace GoldBull.NetTiller.Workflow.Harness;

/// <summary>
/// Fake implementation of the command and configuration steps, backed by the harness's <see cref="FakeFleet"/>.
/// </summary>
/// <param name="fleet">The fleet that owns the devices.</param>
/// <param name="domain">The credential domain this registration stands for (<c>default</c> or a service key).</param>
internal sealed class FakeNetTillerSteps(FakeFleet fleet, string domain) : INetTillerCommandSteps, INetTillerConfigSteps
{
	private static string HostOf(DeviceConnectionOverrideV2? connection)
		=> connection?.Host ?? throw new InvalidOperationException("The request names no host.");

	/// <inheritdoc/>
	public async Task<DeviceProbeResultV2> TestConnectionV2Async(DeviceProbeRequestV2 request, CancellationToken cancellationToken = default)
	{
		FakeDevice device = fleet.Device(HostOf(request.Connection));
		int index = await device.BeginAsync(domain, "Probe").ConfigureAwait(false);
		try
		{
			return device.OnProbe?.Invoke(index)
				?? new DeviceProbeResultV2(true, device.Host, request.Connection?.Port ?? 22, request.Connection?.DeviceType, Prompt: device.Host + "#");
		}
		finally
		{
			device.End();
		}
	}

	/// <inheritdoc/>
	public async Task<DeviceDetectResultV2> DetectDeviceTypeV2Async(DeviceDetectRequestV2 request, CancellationToken cancellationToken = default)
	{
		FakeDevice device = fleet.Device(HostOf(request.Connection));
		int index = await device.BeginAsync(domain, "Detect").ConfigureAwait(false);
		try
		{
			// Without a script the device is reachable and no device type matches.
			return device.OnDetect?.Invoke(index, request)
				?? new DeviceDetectResultV2(true, device.Host, request.Connection?.Port ?? 22, Candidates: []);
		}
		finally
		{
			device.End();
		}
	}

	/// <inheritdoc/>
	public Task<PortProfileResultV2> GetPortProfileV2Async(PortProfileRequestV2 request, CancellationToken cancellationToken = default)
	{
		// The step reaches no device: it is answered from the fleet's served profiles, else from the built-in table of NetTiller.Profiles (read with GetPortStateProfile), and it is not a call of any device.
		int index = fleet.RecordPortProfile(request);
		if (fleet.OnPortProfile?.Invoke(index, request) is { } scripted)
		{
			return Task.FromResult(scripted);
		}

		string? deviceType = request.Connection?.DeviceType;
		PortProfileV2? profile = deviceType is not null && fleet.PortProfiles.TryGetValue(deviceType, out PortProfileV2? served) ? served : BuiltInPortProfiles.Dto(deviceType);
		return Task.FromResult(new PortProfileResultV2(profile));
	}

	/// <inheritdoc/>
	public async Task<DeviceCommandResultV2> SendCommandV2Async(DeviceCommandRequestV2 request, CancellationToken cancellationToken = default)
	{
		FakeDevice device = fleet.Device(HostOf(request.Connection));
		int index = await device.BeginAsync(domain, "Command").ConfigureAwait(false);
		try
		{
			device.CommandIntents.Add(request.Intent);
			string output = device.OnCommand?.Invoke(index, request.Command) ?? device.ConfigText(DeviceConfigSource.Running);
			return new DeviceCommandResultV2(request.Command, output, device.Host + "#", OutputTruncated: device.OutputCut?.Invoke(request.Command) ?? false);
		}
		finally
		{
			device.End();
		}
	}

	/// <inheritdoc/>
	public async Task<DeviceCommandBatchResultV2> SendCommandsV2Async(DeviceCommandBatchRequestV2 request, CancellationToken cancellationToken = default)
	{
		FakeDevice device = fleet.Device(HostOf(request.Connection));
		int index = await device.BeginAsync(domain, "Batch").ConfigureAwait(false);
		try
		{
			device.CommandIntents.Add(request.Intent);
			List<DeviceCommandResultV2> results = [];
			bool skipOutput = request.Options.HasFlag(DeviceCommandOptions.SkipOutput);
			foreach (string command in request.Commands)
			{
				string? errorCode = device.CommandError?.Invoke(command);
				string output = device.OnCommand?.Invoke(index, command) ?? device.ConfigText(DeviceConfigSource.Running);
				results.Add(new DeviceCommandResultV2(command, skipOutput ? null : output, device.Host + "#", OutputTruncated: !skipOutput && (device.OutputCut?.Invoke(command) ?? false), ErrorCode: errorCode, Error: errorCode is null ? null : "The device rejected the command.")
				{
					// Like the worker: a failure that is returned (not raised) is not a failure of the library, so it carries no category, and its retry flag is the retry class of its code.
					IsRetriable = errorCode is null ? null : !NetTillerFailure.IsNonRetriableCode(errorCode),
				});
				if (errorCode is not null && request.StopOnError)
				{
					return new DeviceCommandBatchResultV2(results, Completed: false);
				}
			}

			return new DeviceCommandBatchResultV2(results, Completed: true);
		}
		finally
		{
			device.End();
		}
	}

	/// <inheritdoc/>
	public async Task<DeviceConfigSnapshotV2> GetConfigV2Async(DeviceGetConfigRequestV2 request, CancellationToken cancellationToken = default)
	{
		// The worker refuses a request for the keyed hash when it holds no key, before any device is touched.
		if (request.KeyedHash && fleet.ConfigHashKey is null)
		{
			throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The keyed hash is not available on this worker: set the ConfigHashKey option.");
		}

		FakeDevice device = fleet.Device(HostOf(request.Connection));
		int index = await device.BeginAsync(domain, "Get").ConfigureAwait(false);
		try
		{
			string text = device.OnGetConfig?.Invoke(index, request.Source) ?? device.ConfigText(request.Source);
			string hash = request.KeyedHash
				? ConfigHash.ComputeKeyed(text, fleet.ConfigHashKey!)
				: Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
			return new DeviceConfigSnapshotV2(text, hash, request.Source, Length: text.Length) { KeyedHash = request.KeyedHash };
		}
		finally
		{
			device.End();

			// A commit that is still running lands as time passes; a configuration read is what the tests use to measure it.
			device.ObserveRead();
		}
	}

	/// <inheritdoc/>
	public async Task<DeviceConfigResultV2> SendConfigV2Async(DeviceConfigRequestV2 request, CancellationToken cancellationToken = default)
	{
		FakeDevice device = fleet.Device(HostOf(request.Connection));
		int index = await device.BeginAsync(domain, "Send").ConfigureAwait(false);
		try
		{
			device.ConfigRequests.Add(request);
			if (device.OnSendConfig?.Invoke(index, request.Commands) is { } scripted)
			{
				return scripted;
			}

			// The same rules, in the same order, as the step: the persistence rule runs before the device is contacted, so before the guard command.
			ThrowIfConfigWouldNotPersist(device, request);

			if (request.Guard is { } guard)
			{
				string check = device.OnCommand?.Invoke(index, guard.Command) ?? device.ConfigText(DeviceConfigSource.Running);
				if (!string.IsNullOrEmpty(guard.SkipIfMatches) && Regex.IsMatch(check, guard.SkipIfMatches, RegexOptions.Multiline))
				{
					return new DeviceConfigResultV2(Applied: false, Skipped: true);
				}

				if (!string.IsNullOrEmpty(guard.RequireMatches) && !Regex.IsMatch(check, guard.RequireMatches, RegexOptions.Multiline))
				{
					throw NetTillerFailure.Create(DeviceErrorCodes.VERIFY_FAILED, "The guard precondition was not met.");
				}
			}

			// The same as the step: the session is asked, before the first line, whether the save a caller requires could follow the commit.
			if (request.RequireSaveSupport && request.Options.HasFlag(DeviceConfigOptions.CommitAfter) && !device.HasSaveCommand)
			{
				throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The device type has no save command: a commit is what persists configuration on this platform.");
			}

			if (device.CommitModel)
			{
				return SendToCandidate(device, request);
			}

			string? rejected = device.Apply(request.Commands);
			if (rejected is null)
			{
				return new DeviceConfigResultV2(Applied: true);
			}

			int accepted = request.Commands.ToList().IndexOf(rejected);

			// Like the step: inverse lines are sent only once the device has accepted a line, a rejection of the first line leaves it untouched.
			bool rollbackAttempted = accepted >= 1 && request.RollbackCommands is { Count: > 0 };
			if (rollbackAttempted)
			{
				_ = device.Apply(request.RollbackCommands!);
			}

			// The count includes the rejected line, which is where the change stopped, and the lines before it are what the device holds; the three-state outcome is derived from the same facts the step uses.
			return Rejection(
				new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: rejected, RolledBack: rollbackAttempted)
				{
					RollbackAttempted = rollbackAttempted,
					LinesSent = accepted + 1,
					RetainedLineCount = accepted,
				},
				accepted);
		}
		finally
		{
			device.End();
		}
	}

	/// <inheritdoc/>
	public async Task<DeviceConfigSaveResultV2> SaveConfigV2Async(DeviceConfigSaveRequestV2 request, CancellationToken cancellationToken = default)
	{
		FakeDevice device = fleet.Device(HostOf(request.Connection));
		int index = await device.BeginAsync(domain, "Save").ConfigureAwait(false);
		try
		{
			if (device.OnSaveConfig?.Invoke(index) is { } scripted)
			{
				return scripted;
			}

			if (device.CommitModel && !device.HasSaveCommand)
			{
				throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The device type has no save command: a commit is what persists configuration on this platform.");
			}

			device.Save();
			return new DeviceConfigSaveResultV2(true);
		}
		finally
		{
			device.End();
		}
	}

	/// <inheritdoc/>
	public Task<DeviceConfigCommitResultV2> CommitConfigV2Async(DeviceConfigCommitRequestV2 request, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException("The workflows never call the standalone commit.");

	private static void ThrowIfConfigWouldNotPersist(FakeDevice device, DeviceConfigRequestV2 request)
	{
		bool commit = request.Options.HasFlag(DeviceConfigOptions.CommitAfter);

		// The discard option, refused before a session is opened like the step does: it needs a device that can discard its candidate, a commit, a configuration mode to
		// leave, and an error pattern to recognise the rejected line by.
		if (request.Options.HasFlag(DeviceConfigOptions.DiscardCandidateOnError)
			&& (!device.SupportsCandidateDiscard || !commit || request.Options.HasFlag(DeviceConfigOptions.StayInConfigMode) || string.IsNullOrEmpty(request.ErrorPattern)))
		{
			throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The DiscardCandidateOnError option cannot be honoured for this request or device type.");
		}

		if (!device.CommitModel)
		{
			if (commit)
			{
				throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The device type does not support commit.");
			}

			return;
		}

		bool exit = !request.Options.HasFlag(DeviceConfigOptions.StayInConfigMode);
		bool save = request.Options.HasFlag(DeviceConfigOptions.SaveAfter);
		if (save && !device.HasSaveCommand)
		{
			throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The device type has no save command: a commit is what persists configuration on this platform.");
		}

		if (!commit && request.Commands.Count > 0 && (exit || save || device.DiscardsUncommittedOnExit))
		{
			throw NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "The device type applies configuration only when it is committed. Commit it in the same call (CommitAfter).");
		}
	}

	// Completes the result of a rejected push the way the step does: the three-state outcome says what is left on the device (a rollback in effect, the lines that the device accepted and still holds
	// with nothing to undo them, or nothing), and the failure data is that of a rejected line, which is the same answer to the same lines.
	private static DeviceConfigResultV2 Rejection(DeviceConfigResultV2 result, int accepted) => result with
	{
		Rollback = result.RolledBack
			? NetTillerRollbackOutcome.RolledBack
			: result.RollbackAttempted || (accepted >= 1 && result.RetainedLineCount is not 0) ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded,
		FailureKind = DeviceFailureKind.ConfigRejected,
		IsRetriable = false,
	};

	private static DeviceConfigResultV2 SendToCandidate(FakeDevice device, DeviceConfigRequestV2 request)
	{
		bool commit = request.Options.HasFlag(DeviceConfigOptions.CommitAfter);
		bool discard = request.Options.HasFlag(DeviceConfigOptions.DiscardCandidateOnError);
		device.BeginSession();
		try
		{
			// Like Core: a candidate that already holds uncommitted changes (another administrator's, or an earlier push's) refuses the send before the first line.
			// Nothing was written and nothing is discarded.
			if (discard && !device.CandidateIsClean)
			{
				throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The candidate configuration already holds uncommitted changes, so the send was refused before any configuration line was written and nothing was discarded.");
			}

			bool rollbackLines = request.RollbackCommands is { Count: > 0 };

			// Like Core: a committing send that leaves configuration mode discards a failed send by itself on a shared candidate that was clean, unless the step turned that off for rollback lines.
			bool automaticRollback = commit && !request.Options.HasFlag(DeviceConfigOptions.StayInConfigMode) && !rollbackLines && device.SupportsCandidateDiscard && device.CandidateIsClean;
			string? rejected = device.ApplyToCandidate(request.Commands);
			if (rejected is not null && (discard || automaticRollback))
			{
				// Like the step after a confirmed discard: the candidate is clean again, no inverse line is sent, and the device holds none of the lines.
				device.DiscardCandidate();
				return Rejection(
					new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: rejected)
					{
						LinesSent = request.Commands.ToList().IndexOf(rejected) + 1,
						RetainedLineCount = 0,
					},
					accepted: 0);
			}

			if (rejected is not null && device.DiscardsUncommittedOnExit)
			{
				// Like the step on a private candidate (no commit line among the lines): the lines before the rejected one were accepted into a candidate that is discarded
				// when the session leaves configuration mode, so the device holds none of them. No rollback is sent into it, and the count is reported as zero.
				return Rejection(
					new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: rejected)
					{
						LinesSent = request.Commands.ToList().IndexOf(rejected) + 1,
						RetainedLineCount = 0,
					},
					accepted: 0);
			}

			if (rejected is not null)
			{
				// Like the step: the rollback lines of a committing push are committed on a shared candidate. Elsewhere they only reach the candidate and are never reported as a rollback in effect.
				int accepted = request.Commands.ToList().IndexOf(rejected);
				bool rollbackAttempted = accepted >= 1 && rollbackLines;
				bool rolledBack = false;
				string? rollbackError = null;
				if (rollbackAttempted)
				{
					_ = device.ApplyToCandidate(request.RollbackCommands!);
					(rolledBack, rollbackError) = commit && device.SupportsCandidateDiscard
						? CommitRollback(device)
						: (false, "The rollback lines were applied to the candidate configuration only and were not committed.");
				}

				return Rejection(
					new DeviceConfigResultV2(
						Applied: false,
						ErrorDetected: true,
						ErrorLine: rejected,
						RolledBack: rolledBack,
						RollbackError: rollbackError)
					{
						RollbackAttempted = rollbackAttempted,
						LinesSent = accepted + 1,
						RetainedLineCount = accepted,
					},
					accepted);
			}

			if (!commit)
			{
				return new DeviceConfigResultV2(Applied: true);
			}

			FakeCommitResult outcome = device.OnCommit?.Invoke(device.NextCommitIndex()) ?? FakeCommitResult.Confirmed;
			if (outcome == FakeCommitResult.Unconfirmed)
			{
				throw NetTillerFailure.Create(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, "The device did not report the outcome of the commit.");
			}

			if (outcome == FakeCommitResult.ConfirmedThenLaterStepFailed)
			{
				device.CommitCandidate();
				throw NetTillerFailure.Create(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, "The commit completed but a later step failed (leaving configuration mode). The change is on the device: do not retry it or roll it back blindly.");
			}

			device.CommitCandidate();
			return new DeviceConfigResultV2(Applied: true, Committed: true);
		}
		finally
		{
			device.EndSession();
		}
	}

	private static (bool RolledBack, string? Error) CommitRollback(FakeDevice device)
	{
		FakeCommitResult outcome = device.OnCommit?.Invoke(device.NextCommitIndex()) ?? FakeCommitResult.Confirmed;
		if (outcome == FakeCommitResult.Unconfirmed)
		{
			return (false, "The device did not report the outcome of the commit of the rollback lines.");
		}

		device.CommitCandidate();
		return (true, null);
	}
}
