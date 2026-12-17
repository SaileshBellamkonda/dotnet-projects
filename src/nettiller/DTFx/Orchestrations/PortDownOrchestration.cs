// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Implements <see cref="NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME"/>: diagnoses and, optionally, remediates down
/// interfaces on one device, and returns a <see cref="PortDownResultV2"/>, never faulting on a device- or interface-level
/// failure.
/// </summary>
/// <remarks>
/// <para>
/// The flow is: resolve the device type (<see cref="PortDownInputV2.Target"/>'s own, or detected), read the profile of its platform with the
/// <see cref="INetTillerCommandActivities.GetPortProfileV2Async"/> activity (once per run), read every interface's status in one batch, classify each one with <see cref="PortStateClassifier"/>, run the diagnostic bundle
/// for an interface that is not up when <see cref="PortDownActions.Diagnose"/> is requested, and, for an interface still
/// down when <see cref="PortDownActions.Remediate"/> is requested, apply <see cref="PortDownPolicy"/>, wait out
/// <see cref="PortDownInputV2.HoldDown"/> (not waited in a dry run), and bounce it. A bounce is two child <c>NetTiller/Config/Push</c> runs
/// (shutdown, wait <see cref="PortDownInputV2.BounceDelay"/>, no-shutdown), each guarded to skip a line already in effect and verified
/// against the platform's own state patterns, so a concurrent change or a retried child never sends a line twice. A shutdown push that finds
/// the interface already shut down (someone else's change, in the window since the last read) leaves it as found and ends the interface as
/// <see cref="PortDownOutcome.SkippedAdminDown"/> for an operator to review, instead of continuing the bounce. Interfaces run one at a time: a
/// device holds one session by default.
/// </para>
/// <para>
/// The profile is plain data that the worker reads from its driver registry, so a platform that a host or a plug-in registered takes part in the flow without a change to it, and the result is recorded in the history like any other activity
/// result: a replay is served the recorded profile and never asks again. The orchestration compiles the data into a <see cref="PortPlatformProfile"/> on every run. A platform without a profile ends the device as <see cref="PortDownResultV2.Unsupported"/>;
/// an activity that fails, or data the orchestration cannot compile, ends it as <see cref="DeviceOutcome.Failed"/>.
/// </para>
/// <para>
/// An interface may be named by an abbreviation the device accepts (<c>Gi0/1</c>); commands are sent with the name as supplied. The full name the
/// device reports in the status output (<see cref="PortDownInterfaceResultV2.DeviceInterface"/>) is also matched against
/// <see cref="PortDownInputV2.AllowPatterns"/> and <see cref="PortDownInputV2.DenyPatterns"/>, used for the diagnostic commands, and used to report a second
/// input for the same port as <see cref="PortDownOutcome.Duplicate"/>. An abbreviation the device cannot resolve ends as <see cref="PortDownOutcome.NotFound"/>.
/// </para>
/// <para>
/// When <see cref="PortDownInputV2.Target"/> names no device type, it is detected once (the detection request itself names none) and the detected
/// type, not the target's empty one, is named by every later request: the status batch, the diagnostics, each single-status re-read, and the target of
/// both child <c>NetTiller/Config/Push</c> runs. The platform profile and the driver therefore always agree: a credential domain that configures no
/// device type works, and one that configures a different type is no longer run with a driver the profile did not choose. Both depend on the worker honoring a
/// per-request device type; where it does not (<c>AllowRequestConnectionOverride</c> is <see langword="false"/> and the detected type differs from the configured one), the
/// profile read is refused and the device ends as <see cref="DeviceOutcome.Failed"/>. A type the caller supplied is sent exactly as supplied. The reported
/// <see cref="PortDownResultV2.DeviceName"/> is the target's own.
/// </para>
/// <para>
/// Sending nothing to Junos without <see cref="PortDownInputV2.AllowSharedCandidateCommit"/>, and to Linux
/// without a matching <see cref="PortDownInputV2.AllowPatterns"/> entry, is <see cref="PortDownPolicy"/>'s decision, not this
/// class's; see <see cref="PortPlatformProfile.SharedCandidate"/> and <see cref="PortPlatformProfile.RequiresExplicitAllow"/>. PAN-OS shares its candidate
/// too, but never reaches that check: its profile has no state patterns, so every interface classifies as <see cref="PortState.Unknown"/> and ends as
/// <see cref="PortDownOutcome.Diagnosed"/> or <see cref="PortDownOutcome.Unverifiable"/> first.
/// </para>
/// </remarks>
/// <seealso cref="PortDownInputV2"/>
[Orchestration(Name = NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME, Version = NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class PortDownOrchestration : OrchestrationBase<PortDownInputV2, PortDownResultV2>
{
	/// <inheritdoc/>
	protected override async Task<PortDownResultV2> ExecuteAsync(EOrchestrationContext context, PortDownInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerOrchestrationSupport.Require(OrchestrationInputValidation.ValidatePortDown(input), nameof(input));

		// The device every request names. It starts as the caller's target (the detection request goes out with it) and is reissued with the detected type once
		// detection has answered, because a request that names no type fails where the credential domain configures none, and runs a driver the profile did not
		// choose where it configures a different one.
		DeviceTargetV2 target = input.Target;
		DeviceConnectionOverrideV2 connection = NetTillerOrchestrationSupport.ToConnection(target);
		INetTillerCommandActivities readCommands = NetTillerOrchestrationSupport.CreateCommandActivities(context, input.Target, input.Retry);

		(string? deviceType, bool detected, string? errorCode, string? error) = await ResolveDeviceTypeAsync().ConfigureAwait(true);
		if (errorCode is not null)
		{
			return new PortDownResultV2(input.Target.Name, DeviceOutcome.Failed) { DeviceType = deviceType, DeviceTypeDetected = detected, ErrorCode = errorCode, Error = error };
		}

		// The profile is read once a device type is known, and only then: a detection that found nothing has no platform to ask about.
		PortPlatformProfile? profile = null;
		if (!string.IsNullOrWhiteSpace(deviceType))
		{
			if (detected)
			{
				// A type was detected: from here on every request, the profile read included, and both child pushes, name it instead of the target's empty type.
				target = input.Target with { DeviceType = deviceType };
				connection = NetTillerOrchestrationSupport.ToConnection(target);
			}

			(profile, errorCode, error) = await ReadProfileAsync().ConfigureAwait(true);
			if (errorCode is not null)
			{
				return new PortDownResultV2(input.Target.Name, DeviceOutcome.Failed) { DeviceType = deviceType, DeviceTypeDetected = detected, ErrorCode = errorCode, Error = error };
			}
		}

		if (profile is null)
		{
			return new PortDownResultV2(input.Target.Name, DeviceOutcome.Succeeded) { DeviceType = deviceType, DeviceTypeDetected = detected, Unsupported = true };
		}

		Dictionary<string, (PortState State, string? DeviceName)> states;
		try
		{
			states = await ReadStatusAsync(profile).ConfigureAwait(true);
		}
		catch (DurableTaskFailedException exception)
		{
			(string code, string message) = NetTillerOrchestrationSupport.Describe(exception);
			return new PortDownResultV2(input.Target.Name, DeviceOutcome.Failed) { DeviceType = deviceType, DeviceTypeDetected = detected, ErrorCode = code, Error = message };
		}

		List<PortDownInterfaceResultV2> results = [];
		HashSet<string> seen = new(input.Interfaces.Count, StringComparer.OrdinalIgnoreCase);
		foreach (string name in input.Interfaces)
		{
			(PortState state, string? deviceName) = states.GetValueOrDefault(name, (PortState.Unknown, null));

			// Two inputs the device reports under one name (Gi0/1 and GigabitEthernet0/1) are one port: it is never processed twice.
			if (!seen.Add(deviceName ?? name))
			{
				results.Add(new PortDownInterfaceResultV2(name, state, PortDownOutcome.Duplicate) { DeviceInterface = deviceName, FinalState = state });
				continue;
			}

			results.Add(await ProcessInterfaceAsync(profile, name, state, deviceName).ConfigureAwait(true));
		}

		return new PortDownResultV2(input.Target.Name, DeviceOutcome.Succeeded) { DeviceType = deviceType, DeviceTypeDetected = detected, Interfaces = results };

		async Task<(string? DeviceType, bool Detected, string? ErrorCode, string? Error)> ResolveDeviceTypeAsync()
		{
			if (!string.IsNullOrWhiteSpace(input.Target.DeviceType))
			{
				return (input.Target.DeviceType, false, null, null);
			}

			try
			{
				DeviceDetectResultV2 detect = await readCommands.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(connection)).ConfigureAwait(true);
				if (!detect.Connected)
				{
					return (null, true, detect.ErrorCode ?? DeviceErrorCodes.CONNECT_FAILED, detect.Error ?? "The device could not be reached to detect its type.");
				}

				return (detect.BestMatch, true, null, null);
			}
			catch (DurableTaskFailedException exception)
			{
				(string code, string message) = NetTillerOrchestrationSupport.Describe(exception);
				return (null, true, code, message);
			}
		}

		// The activity answers from the driver registry of the worker and reaches no device. Its answer is recorded in the history, so a replay is served the same profile, and the profile is compiled from it on every run.
		// A platform without a profile is an answer (no profile); a failure of the activity, and data that cannot be compiled, are errors of the run.
		async Task<(PortPlatformProfile? Profile, string? ErrorCode, string? Error)> ReadProfileAsync()
		{
			try
			{
				PortProfileResultV2 result = await readCommands.GetPortProfileV2Async(new PortProfileRequestV2(connection)).ConfigureAwait(true);
				if (result.Profile is null)
				{
					return (null, null, null);
				}

				return PortPlatformProfile.TryCreate(result.Profile, out PortPlatformProfile? created, out string? problem)
					? (created, null, null)
					: (null, DeviceErrorCodes.UNSUPPORTED, NetTillerOrchestrationSupport.Bound(problem));
			}
			catch (DurableTaskFailedException exception)
			{
				(string code, string message) = NetTillerOrchestrationSupport.Describe(exception);
				return (null, code, message);
			}
		}

		async Task<Dictionary<string, (PortState State, string? DeviceName)>> ReadStatusAsync(PortPlatformProfile profile)
		{
			List<string> commands = [.. input.Interfaces.Select(profile.StatusCommand)];
			DeviceCommandBatchResultV2 batch = await NetTillerOrchestrationSupport.RepeatOwnReadAsync(context, input.Retry, () => readCommands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(commands, connection) { StopOnError = false, Intent = DeviceCommandIntent.ReadOnly })).ConfigureAwait(true);

			Dictionary<string, (PortState State, string? DeviceName)> states = new(input.Interfaces.Count, StringComparer.Ordinal);
			for (int index = 0; index < input.Interfaces.Count; index++)
			{
				DeviceCommandResultV2? result = index < batch.Results.Count ? batch.Results[index] : null;
				states[input.Interfaces[index]] = result is null || !result.IsSuccess()
					? (PortState.Unknown, null)
					: (PortStateClassifier.Classify(profile, result.Output ?? string.Empty, result.OutputTruncated), PortStateClassifier.ReadDeviceName(profile, result.Output ?? string.Empty, result.OutputTruncated));
			}

			return states;
		}

		async Task<PortDownInterfaceResultV2> ProcessInterfaceAsync(PortPlatformProfile profile, string name, PortState initialState, string? deviceName)
		{
			PortDownInterfaceResultV2 result = new(name, initialState, PortDownOutcome.AlreadyUp) { FinalState = initialState, DeviceInterface = deviceName };
			if (initialState is PortState.Up)
			{
				return result;
			}

			if (initialState is PortState.NotFound)
			{
				return result with { Outcome = PortDownOutcome.NotFound };
			}

			IReadOnlyList<DeviceCommandResultV2>? diagnostics = input.Actions.HasFlag(PortDownActions.Diagnose)
				? await RunDiagnosticsAsync(profile, deviceName ?? name).ConfigureAwait(true)
				: null;

			if (!input.Actions.HasFlag(PortDownActions.Remediate))
			{
				return result with { Outcome = PortDownOutcome.Diagnosed, Diagnostics = diagnostics };
			}

			switch (initialState)
			{
				case PortState.AdminDown:
					return result with { Outcome = PortDownOutcome.SkippedAdminDown, Diagnostics = diagnostics };
				case PortState.ErrDisabled:
					return result with { Outcome = PortDownOutcome.ErrDisabled, Diagnostics = diagnostics, RequiresOperator = true };
				case PortState.Unknown:
					return result with { Outcome = PortDownOutcome.Unverifiable, Diagnostics = diagnostics };
			}

			// PortState.OperDown from here: the only state remediation ever acts on.
			if (PortDownPolicy.Evaluate(input, profile, name, deviceName) is { } blocked)
			{
				bool planWhenDryRun = input.DryRun && blocked != PortDownOutcome.SkippedByPolicy;
				return result with
				{
					Outcome = blocked,
					Diagnostics = diagnostics,
					PlannedCommands = planWhenDryRun ? PlannedBounce(profile, name) : null,
				};
			}

			if (!input.DryRun && input.HoldDown > TimeSpan.Zero)
			{
				await context.CreateTimer(context.CurrentUtcDateTime + input.HoldDown, true).ConfigureAwait(true);
				PortState recovered = await ReadOneAsync(profile, name).ConfigureAwait(true);
				switch (recovered)
				{
					case PortState.Up:
						return result with { Outcome = PortDownOutcome.RecoveredWithoutAction, FinalState = recovered, Diagnostics = diagnostics };
					case PortState.AdminDown:
						return result with { Outcome = PortDownOutcome.SkippedAdminDown, FinalState = recovered, Diagnostics = diagnostics };
					case PortState.ErrDisabled:
						return result with { Outcome = PortDownOutcome.ErrDisabled, FinalState = recovered, Diagnostics = diagnostics, RequiresOperator = true };
					case PortState.NotFound:
						return result with { Outcome = PortDownOutcome.NotFound, FinalState = recovered, Diagnostics = diagnostics };
					case PortState.Unknown:
						return result with { Outcome = PortDownOutcome.Unverifiable, FinalState = recovered, Diagnostics = diagnostics };
					case PortState.OperDown:
						break;
				}
			}

			if (input.DryRun)
			{
				return result with { Outcome = PortDownOutcome.Planned, Diagnostics = diagnostics, PlannedCommands = PlannedBounce(profile, name) };
			}

			return await BounceAsync(profile, name, result, diagnostics).ConfigureAwait(true);
		}

		async Task<IReadOnlyList<DeviceCommandResultV2>> RunDiagnosticsAsync(PortPlatformProfile profile, string name)
		{
			List<string> commands = [.. profile.DiagnosticCommands.Select(template => template(name))];
			try
			{
				DeviceCommandBatchResultV2 batch = await NetTillerOrchestrationSupport.RepeatOwnReadAsync(context, input.Retry, () => readCommands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(commands, connection) { StopOnError = false, Intent = DeviceCommandIntent.ReadOnly })).ConfigureAwait(true);
				return batch.Results;
			}
			catch (DurableTaskFailedException)
			{
				return [];
			}
		}

		async Task<PortState> ReadOneAsync(PortPlatformProfile profile, string name)
		{
			try
			{
				DeviceCommandResultV2 status = await NetTillerOrchestrationSupport.RepeatOwnReadAsync(context, input.Retry, () => readCommands.SendCommandV2Async(new DeviceCommandRequestV2(profile.StatusCommand(name), connection) { Intent = DeviceCommandIntent.ReadOnly })).ConfigureAwait(true);
				return status.IsSuccess() ? PortStateClassifier.Classify(profile, status.Output ?? string.Empty, status.OutputTruncated) : PortState.Unknown;
			}
			catch (DurableTaskFailedException)
			{
				return PortState.Unknown;
			}
		}

		async Task<PortDownInterfaceResultV2> BounceAsync(PortPlatformProfile profile, string name, PortDownInterfaceResultV2 result, IReadOnlyList<DeviceCommandResultV2>? diagnostics)
		{
			IReadOnlyList<string> shutdown = PortDownPolicy.ShutdownCommands(profile, name);
			IReadOnlyList<string> noShutdown = PortDownPolicy.NoShutdownCommands(profile, name);

			PortState lastState = PortState.OperDown;
			int attempts;
			for (attempts = 0; attempts < input.MaxBounceAttempts; attempts++)
			{
				ConfigPushResultV2 down = await PushAsync(profile, name, shutdown, noShutdown, profile.AdminDownPatterns, profile.AdminDownPatterns, null).ConfigureAwait(true);
				if (down.Outcome is ConfigPushOutcome.AlreadyApplied)
				{
					// The guard found the interface already shut down: someone else's change since the last read. Left as found, not bounced.
					return result with { Outcome = PortDownOutcome.SkippedAdminDown, Diagnostics = diagnostics, BounceAttempts = attempts, FinalState = PortState.AdminDown, RequiresOperator = true, Error = "The interface was already shut down when the bounce began; it was left as found." };
				}

				if (down.Outcome is not ConfigPushOutcome.Applied)
				{
					return result with
					{
						Outcome = PortDownOutcome.RemediationFailed,
						Diagnostics = diagnostics,
						BounceAttempts = attempts + 1,
						RequiresOperator = PortDownPolicy.RequiresOperatorAfter(down),
						ErrorCode = down.ErrorCode ?? DeviceErrorCodes.CONFIG_REJECTED,
						Error = down.Error is null ? "The device did not confirm that the interface was shut down." : NetTillerOrchestrationSupport.Bound(down.Error),
					};
				}

				if (input.BounceDelay > TimeSpan.Zero)
				{
					await context.CreateTimer(context.CurrentUtcDateTime + input.BounceDelay, true).ConfigureAwait(true);
				}

				ConfigPushResultV2 up = await PushAsync(profile, name, noShutdown, null, profile.OperUpPatterns, [], profile.AdminDownPatterns).ConfigureAwait(true);
				if (up.Outcome is ConfigPushOutcome.Unknown)
				{
					// The device's state after the no-shutdown push is unconfirmed: read it, but send nothing more.
					PortState unknownState = await ReadOneAsync(profile, name).ConfigureAwait(true);
					return result with
					{
						Outcome = PortDownOutcome.LeftShutdown,
						Diagnostics = diagnostics,
						BounceAttempts = attempts + 1,
						FinalState = unknownState,
						RequiresOperator = true,
						ErrorCode = up.ErrorCode ?? DeviceErrorCodes.CONFIG_REJECTED,
						Error = up.Error is null ? "The device did not confirm that the interface was brought back up." : NetTillerOrchestrationSupport.Bound(up.Error),
					};
				}

				if (up.Outcome is not (ConfigPushOutcome.Applied or ConfigPushOutcome.AlreadyApplied))
				{
					PortDownInterfaceResultV2? leftShutdown = await RecoverFromFailedUpPushAsync(profile, name, result, diagnostics, noShutdown, up, attempts).ConfigureAwait(true);
					if (leftShutdown is not null)
					{
						return leftShutdown;
					}
				}

				PortState recoveredState = await PollForRecoveryAsync(profile, name).ConfigureAwait(true);
				lastState = recoveredState;
				if (recoveredState is not PortState.Up)
				{
					continue;
				}

				if (input.StabilizationPeriod > TimeSpan.Zero)
				{
					await context.CreateTimer(context.CurrentUtcDateTime + input.StabilizationPeriod, true).ConfigureAwait(true);
					PortState stable = await ReadOneAsync(profile, name).ConfigureAwait(true);

					// A read that cannot say whether the port is up is no proof that it went down again: the bounce brought it up, and nothing shows that it stayed up.
					if (stable is PortState.Unknown)
					{
						return result with { Outcome = PortDownOutcome.Unverifiable, Diagnostics = diagnostics, BounceAttempts = attempts + 1, FinalState = stable };
					}

					if (stable is not PortState.Up)
					{
						return result with { Outcome = PortDownOutcome.Flapping, Diagnostics = diagnostics, BounceAttempts = attempts + 1, FinalState = stable };
					}
				}

				return result with { Outcome = PortDownOutcome.Restored, Diagnostics = diagnostics, BounceAttempts = attempts + 1, FinalState = PortState.Up };
			}

			// The last read decides what is claimed: a port that was never seen to be down again is not "still down", it is not verified.
			return result with { Outcome = lastState is PortState.Unknown ? PortDownOutcome.Unverifiable : PortDownOutcome.StillDown, Diagnostics = diagnostics, BounceAttempts = attempts, FinalState = lastState };
		}

		// A no-shutdown push that did not end applied or already-applied gets one guarded retry when the interface is confirmed still shut down
		// (the guard skips it if the interface is already up by then); a second failure, or a state that is neither up nor confirmed shut down,
		// leaves the interface for an operator to review, instead of retrying forever or guessing at its state.
		async Task<PortDownInterfaceResultV2?> RecoverFromFailedUpPushAsync(PortPlatformProfile profile, string name, PortDownInterfaceResultV2 result, IReadOnlyList<DeviceCommandResultV2>? diagnostics, IReadOnlyList<string> noShutdown, ConfigPushResultV2 failedUp, int attemptIndex)
		{
			PortState reread = await ReadOneAsync(profile, name).ConfigureAwait(true);
			if (reread is PortState.Up or PortState.OperDown)
			{
				// The interface is administratively up either way; let the caller poll for operational recovery.
				return null;
			}

			if (reread is not PortState.AdminDown)
			{
				return result with { Outcome = PortDownOutcome.LeftShutdown, Diagnostics = diagnostics, BounceAttempts = attemptIndex + 1, FinalState = reread, RequiresOperator = true, ErrorCode = failedUp.ErrorCode ?? DeviceErrorCodes.CONFIG_REJECTED, Error = failedUp.Error is null ? "The device did not confirm that the interface was brought back up." : NetTillerOrchestrationSupport.Bound(failedUp.Error) };
			}

			ConfigPushResultV2 retry = await PushAsync(profile, name, noShutdown, null, profile.OperUpPatterns, [], profile.AdminDownPatterns).ConfigureAwait(true);
			return retry.Outcome is ConfigPushOutcome.Applied or ConfigPushOutcome.AlreadyApplied
				? null
				: result with { Outcome = PortDownOutcome.LeftShutdown, Diagnostics = diagnostics, BounceAttempts = attemptIndex + 1, FinalState = PortState.AdminDown, RequiresOperator = true, ErrorCode = retry.ErrorCode ?? DeviceErrorCodes.CONFIG_REJECTED, Error = retry.Error is null ? "The device did not confirm that the interface was brought back up." : NetTillerOrchestrationSupport.Bound(retry.Error) };
		}

		async Task<PortState> PollForRecoveryAsync(PortPlatformProfile profile, string name)
		{
			BackoffSchedule schedule = new(input.RecoveryInterval, 1.0, input.RecoveryInterval);
			DateTime start = context.CurrentUtcDateTime;
			for (int attempt = 0; ; attempt++)
			{
				PortState state = await ReadOneAsync(profile, name).ConfigureAwait(true);
				if (state is PortState.Up)
				{
					return state;
				}

				TimeSpan elapsed = context.CurrentUtcDateTime - start;
				if (schedule.NextDelay(attempt, elapsed, input.RecoveryTimeout) is not { } wait)
				{
					return state;
				}

				await context.CreateTimer(context.CurrentUtcDateTime + wait, true).ConfigureAwait(true);
			}
		}

		async Task<ConfigPushResultV2> PushAsync(PortPlatformProfile profile, string name, IReadOnlyList<string> commands, IReadOnlyList<string>? rollback, IReadOnlyList<string> skipIfMatches, IReadOnlyList<string> expectPatterns, IReadOnlyList<string>? forbidPatterns)
		{
			ConfigChangeV2 change = new(commands)
			{
				Guard = new DeviceConfigGuardV2(profile.StatusCommand(name), SkipIfMatches: PortDownPolicy.CombinePatterns(skipIfMatches)),
				Verify = new ConfigVerifyV2([profile.StatusCommand(name)], expectPatterns)
				{
					ForbidPatterns = forbidPatterns,
					Timeout = input.RecoveryTimeout,
					Interval = input.RecoveryInterval,
				},
				RollbackCommands = rollback,
				SaveMode = ConfigPushSaveMode.None,
				BackupBeforeChange = false,
				CaptureAfterChange = false,
				CommitAfter = profile.CommitAfter,

				// Linux (the only platform that requires an explicit allow pattern) has no default error pattern, so the push opts out of detection on purpose: the state read back by the verification decides, not the reply to a line.
				NoDefaultErrorPattern = profile.RequiresExplicitAllow,
			};

			ConfigPushInputV2 pushInput = new(target, change) { Retry = input.Retry };
			try
			{
				string instanceId = context.BaseContext.OrchestrationInstance.InstanceId;
				return await context.CreateSubOrchestrationInstance<ConfigPushResultV2>(
					NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME,
					NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION,
					instanceId.Length > 220 ? context.NewGuid().ToString("N") : $"{instanceId}_{context.NewGuid():N}",
					pushInput).ConfigureAwait(true);
			}
			catch (SubOrchestrationFailedException exception)
			{
				// A faulted child leaves the device's state unconfirmed, the same as the push orchestration's own Unknown outcome.
				(string code, string message) = NetTillerOrchestrationSupport.Describe(exception);
				return new ConfigPushResultV2(input.Target.Name, ConfigPushOutcome.Unknown) { ErrorCode = code, Error = message };
			}
		}

		static IReadOnlyList<string> PlannedBounce(PortPlatformProfile profile, string name)
			=> [.. PortDownPolicy.ShutdownCommands(profile, name), .. PortDownPolicy.NoShutdownCommands(profile, name)];
	}
}
