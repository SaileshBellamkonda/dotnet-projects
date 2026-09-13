// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Implements <see cref="NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME"/>: changes one device's configuration safely
/// and returns a <see cref="ConfigPushResultV2"/>, never faulting on a device-level failure.
/// </summary>
/// <remarks>
/// <para>
/// The flow is guard, backup, apply, verify, rollback on failure, save on success. Every branch is decided by
/// <see cref="ConfigPushPolicy"/>, a pure function of the results of the steps that ran; this class runs the step the
/// policy names, classifies the outcome, and feeds it back. Read-only steps (the guard check, the backup, the
/// verification commands) use the retrying client. The applying activity and the save are never retried by the
/// orchestration: a retried apply is made safe by the guard inside the activity's session instead.
/// </para>
/// <para>
/// Verification failures repeat after durable timers (<see cref="BackoffSchedule"/>) until the verification timeout, so
/// a device that needs time to converge is not rolled back early. The change is saved only after it verified.
/// </para>
/// <para>
/// The patterns of a verification (and of a commit read-back) are judged here, on the output the activity returned, which the worker caps
/// (<c>MaxOutputLength</c>, <c>MaxBatchOutputLength</c>). A result whose output was cut (<see cref="DeviceCommandResultV2.OutputTruncated"/>)
/// is never taken for the whole output: neither an absent pattern nor a matching one proves anything (a pattern that ends in <c>$</c> or <c>\b</c> also
/// matches where the text was cut), so the check fails closed (see <see cref="PatternEvaluator.Evaluate"/>) as <see cref="DeviceErrorCodes.UNSUPPORTED"/>
/// (the verification cannot be judged at this limit) rather than as a pass or a mismatch. The guard's check decides nothing on a cut output
/// (see <see cref="PatternEvaluator.EvaluateGuard"/>): the push goes on, and the applying activity repeats the guard over the full output. A skip that the activity then
/// reports ends the push as <see cref="ConfigPushOutcome.AlreadyApplied"/> without a verification or a save (the trade-off is described on
/// <see cref="ConfigPushPolicy"/>).
/// </para>
/// <para>
/// A push with <see cref="ConfigPushSaveMode.Save"/> that commits on IOS-XR, Junos or PAN-OS, which have no save command, is refused by the applying step before its first line (<see cref="DeviceConfigRequestV2.RequireSaveSupport"/>).
/// </para>
/// <para>
/// Platforms with a commit model are supported through <see cref="ConfigChangeV2.CommitAfter"/>: the change is applied and committed by
/// one activity call, and a failed verification is undone by a second call that sends the rollback lines and commits them (the
/// change is already committed by then). A commit that the device does not confirm is never retried or rolled back blindly: the
/// orchestration reads the device back with the retrying read-only clients, on the verification's polling schedule, until
/// <see cref="ConfigChangeV2.CommitReconcileTimeout"/>, and ends as applied, not applied, or unknown (see <see cref="ConfigPushPolicy"/>).
/// </para>
/// <para>
/// What a failed apply left on the device is read in three states (<see cref="NetTillerRollbackOutcome"/>), from the result of the activity or from the reason of its failure, never from the text of a message:
/// <see cref="NetTillerRollbackOutcome.RolledBack"/> ends the push as <see cref="ConfigPushOutcome.RolledBack"/>; <see cref="NetTillerRollbackOutcome.NotNeeded"/> ends it as failed with nothing to undo, unless the
/// line counts of the worker say that lines went out, in which case the more cautious reading wins; <see cref="NetTillerRollbackOutcome.Unknown"/> is a failed and uncertain end, never a success: the push ends as
/// <see cref="ConfigPushOutcome.Failed"/> with <see cref="ConfigPushResultV2.PartiallyApplied"/> set when only part of the change may be on the device or a rollback is unconfirmed, or with
/// <see cref="ConfigPushResultV2.ChangeApplied"/> set when the complete change is still on it (<see cref="ConfigPushOutcome.Unknown"/> is reserved for a commit that the device did not confirm), and in both cases the text of the
/// error starts with a fixed advice to read the device's configuration before anything is sent to it again, so that the advice survives the bound on the text. A failure that carries no code of the activity (the worker
/// was lost) says nothing about the device and is read as unknown. The failure data of the read-only calls (<c>IsRetriable</c> with <c>FailureKind</c>) decides whether a failed verification is checked again. The reads of the push are declared as reads (<see cref="DeviceCommandIntent.ReadOnly"/>), so a failure of one keeps the retriable code of its kind. A guard check or a
/// verification whose read fails because a pattern of the driver or of the prompt ran out of match time (<see cref="DeviceErrorCodes.PATTERN_TIMEOUT"/>) or whose reply came back incomplete (<see cref="DeviceErrorCodes.READ_INCOMPLETE"/>) is made again too, by the orchestration itself (up to
/// <see cref="DeviceRetryPolicyV2.MaxAttempts"/> reads) and by the verification loop: those reads only read, and a failed read is never taken for a pass.
/// </para>
/// </remarks>
/// <seealso cref="ConfigPushInputV2"/>
[Orchestration(Name = NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, Version = NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class ConfigPushOrchestration : OrchestrationBase<ConfigPushInputV2, ConfigPushResultV2>
{
	/// <inheritdoc/>
	protected override async Task<ConfigPushResultV2> ExecuteAsync(EOrchestrationContext context, ConfigPushInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerOrchestrationSupport.Require(OrchestrationInputValidation.ValidateConfigPush(input), nameof(input));

		PushRun run = new(context, input);
		ConfigPushDecision decision = ConfigPushPolicy.Start(run.Plan);

		while (!decision.IsCompleted)
		{
			if (decision.Wait > TimeSpan.Zero)
			{
				await context.CreateTimer(context.CurrentUtcDateTime + decision.Wait, true).ConfigureAwait(true);
			}

			ConfigPushStepResult step = await run.RunStepAsync(decision.Next).ConfigureAwait(true);
			decision = ConfigPushPolicy.Advance(run.Plan, decision, step);
		}

		return await run.BuildResultAsync(decision).ConfigureAwait(true);
	}

	/// <summary>
	/// Holds the activity clients and the facts collected while one push runs.
	/// </summary>
	private sealed class PushRun
	{
		private const DeviceConfigOptions APPLY_OPTIONS = DeviceConfigOptions.SkipOutput | DeviceConfigOptions.OnErrorReturnOutput;

		// What a failed push that left the device in an unknown state tells the operator (the Rollback of the decision is Unknown): the result is neither a success nor a device that is known to be untouched.
		private const string UNKNOWN_STATE_ADVICE = "The device may not be in its pre-change state. Read its configuration before sending anything to it again.";

		private const string VERIFY_OUTPUT_CUT_MESSAGE = "The verification output was cut at the worker's output limit (MaxOutputLength or MaxBatchOutputLength), so its patterns cannot be judged. Narrow the verification commands or raise the limit.";

		// The polling cadence of the read-back after an unconfirmed commit when the change has no verification to take it from (the defaults of ConfigVerifyV2).
		private static readonly BackoffSchedule _defaultReconcileSchedule = new(TimeSpan.FromSeconds(5), 1.5, TimeSpan.FromSeconds(30));

		private readonly EOrchestrationContext _context;
		private readonly ConfigPushInputV2 _input;
		private readonly ConfigChangeV2 _change;
		private readonly DeviceConnectionOverrideV2 _connection;
		private readonly INetTillerCommandActivities _readCommands;
		private readonly INetTillerConfigActivities _readConfig;
		private readonly INetTillerConfigActivities _changeConfig;

		private readonly DeviceConfigOptions _applyOptions;
		private readonly TimeSpan? _commitTimeout;

		private string? _beforeSha256;
		private string? _reconcileSha256;
		private string? _lastError;
		private DateTime? _verifyStart;
		private DateTime? _reconcileStart;
		private int _verifyAttempts;
		private int _reconcileAttempts;
		private bool _guardUndecided;
		private bool _applyReached;
		private bool _committed;
		private bool _reconciled;

		public PushRun(EOrchestrationContext context, ConfigPushInputV2 input)
		{
			_context = context;
			_input = input;
			_change = input.Change;
			_connection = NetTillerOrchestrationSupport.ToConnection(input.Target);
			_readCommands = NetTillerOrchestrationSupport.CreateCommandActivities(context, input.Target, input.Retry);
			_readConfig = NetTillerOrchestrationSupport.CreateConfigReader(context, input.Target, input.Retry);
			_changeConfig = NetTillerOrchestrationSupport.CreateChangeActivities(context, input.Target);

			// Without a commit the options and the commit timeout are exactly what they were before commit-model platforms were supported.
			DeviceConfigOptions options = APPLY_OPTIONS;
			options = _change.CommitAfter ? options | DeviceConfigOptions.CommitAfter : options;
			options = _change.NoDefaultErrorPattern ? options | DeviceConfigOptions.NoDefaultErrorPattern : options;
			_applyOptions = options;
			_commitTimeout = _change.CommitAfter ? _change.CommitTimeout : null;

			ConfigVerifyV2? verify = _change.Verify;
			BackoffSchedule? verifySchedule = verify is null ? null : new BackoffSchedule(verify.Interval, verify.BackoffCoefficient, verify.MaxInterval);
			Plan = new ConfigPushPlan(
				HasGuard: _change.Guard is not null,
				BackupBeforeChange: _change.BackupBeforeChange,
				HasVerify: verify is not null,
				HasRollback: _change.RollbackCommands is { Count: > 0 },
				SaveAfterVerify: _change.SaveMode is ConfigPushSaveMode.Save or ConfigPushSaveMode.SaveIfSupported,
				VerifyTimeout: verify?.Timeout ?? TimeSpan.Zero,
				VerifySchedule: verifySchedule,
				SaveIfSupported: _change.SaveMode == ConfigPushSaveMode.SaveIfSupported,
				ReconcileTimeout: _change.CommitReconcileTimeout,
				ReconcileSchedule: verifySchedule ?? _defaultReconcileSchedule);
		}

		public ConfigPushPlan Plan { get; }

		public Task<ConfigPushStepResult> RunStepAsync(ConfigPushPhase phase) => phase switch
		{
			ConfigPushPhase.Guard => GuardAsync(),
			ConfigPushPhase.Backup => BackupAsync(),
			ConfigPushPhase.Apply => ApplyAsync(),
			ConfigPushPhase.Verify => VerifyAsync(),
			ConfigPushPhase.Rollback => RollbackAsync(),
			ConfigPushPhase.Save => SaveAsync(),
			ConfigPushPhase.ReconcileApply => ReconcileAsync(afterApply: true),
			ConfigPushPhase.ReconcileRollback => ReconcileAsync(afterApply: false),
			_ => throw new InvalidOperationException("The push has no step to run."),
		};

		public async Task<ConfigPushResultV2> BuildResultAsync(ConfigPushDecision decision)
		{
			ConfigPushOutcome outcome = decision.Outcome ?? ConfigPushOutcome.Failed;

			// A read-back that ended the push already holds the latest hash; every other push reads it once, best effort.
			string? afterSha256 = null;
			if (_applyReached && _change.CaptureAfterChange)
			{
				afterSha256 = _reconcileSha256 ?? await TryReadHashAsync().ConfigureAwait(true);
			}

			return new ConfigPushResultV2(_input.Target.Name, outcome)
			{
				ErrorCode = decision.ErrorCode,
				Error = decision.ErrorCode is null ? null : NetTillerOrchestrationSupport.Bound(DescribeEnd(decision)),
				BeforeSha256 = _beforeSha256,
				AfterSha256 = afterSha256,
				ChangeApplied = decision.ChangeApplied,
				PartiallyApplied = decision.PartiallyApplied,
				Saved = outcome == ConfigPushOutcome.Applied && Plan.SaveAfterVerify && !decision.SaveUnsupported,
				RollbackAttempted = decision.RollbackAttempted,
				VerifyAttempts = _verifyAttempts,
				Committed = _committed,
				CommitReconciled = _reconciled,
				SaveUnsupported = decision.SaveUnsupported,
			};
		}

		private async Task<ConfigPushStepResult> GuardAsync()
		{
			DeviceConfigGuardV2 guard = _change.Guard!;
			try
			{
				DeviceCommandResultV2 check = await NetTillerOrchestrationSupport.RepeatOwnReadAsync(_context, _input.Retry, () => _readCommands.SendCommandV2Async(new DeviceCommandRequestV2(guard.Command, _connection) { Intent = DeviceCommandIntent.ReadOnly })).ConfigureAwait(true);
				if (!check.IsSuccess())
				{
					return Fault(check.ErrorCode, "The guard command failed.", NetTillerOrchestrationSupport.IsRetriable(check));
				}

				// A cut output decides nothing here (see PatternEvaluator.EvaluateGuard): the applying activity repeats the guard over the whole output, and a
				// skip that it finds then is the guard's answer, not the sign of an earlier attempt of the activity.
				_guardUndecided = check.OutputTruncated;

				return PatternEvaluator.EvaluateGuard(check.Output ?? string.Empty, guard, check.OutputTruncated) switch
				{
					GuardVerdict.AlreadyApplied => new ConfigPushStepResult(ConfigPushStepKind.GuardSkip),
					GuardVerdict.PreconditionFailed => Reject("The guard precondition was not met.", ConfigPushStepKind.GuardRejected),
					_ => new ConfigPushStepResult(ConfigPushStepKind.Succeeded),
				};
			}
			catch (DurableTaskFailedException exception)
			{
				return Fault(exception);
			}
		}

		private async Task<ConfigPushStepResult> BackupAsync()
		{
			try
			{
				DeviceConfigSnapshotV2 snapshot = await _readConfig.GetConfigV2Async(new DeviceGetConfigRequestV2(_connection)).ConfigureAwait(true);
				_beforeSha256 = snapshot.Sha256;
				return new ConfigPushStepResult(ConfigPushStepKind.Succeeded);
			}
			catch (DurableTaskFailedException exception)
			{
				return Fault(exception);
			}
		}

		private async Task<ConfigPushStepResult> ApplyAsync()
		{
			_applyReached = true;
			DeviceConfigRequestV2 request = new(_change.Commands, _connection)
			{
				Options = _applyOptions,
				// A push that must save has the applying step refuse before the first line where that save could only be refused after it.
				RequireSaveSupport = _change.SaveMode == ConfigPushSaveMode.Save,
				Guard = _change.Guard,
				ErrorPattern = _change.ErrorPattern,
				ReadTimeout = _change.ReadTimeout,
				RollbackCommands = _change.RollbackCommands,
				CommitTimeout = _commitTimeout,
			};

			try
			{
				DeviceConfigResultV2 result = await _changeConfig.SendConfigV2Async(request).ConfigureAwait(true);
				if (result.Skipped)
				{
					return new ConfigPushStepResult(_guardUndecided ? ConfigPushStepKind.GuardSkipAfterUndecidedGuard : ConfigPushStepKind.GuardSkip);
				}

				if (result.ErrorDetected || !result.Applied)
				{
					// The rollback is read from the three-state outcome the activity reports, never from the text of its messages; a rollback that was sent and did not succeed is an attempt.
					// A worker that sets only the flag of the rollback that succeeded (the first form of the result) is read the same way; one that reports the other states is believed.
					NetTillerRollbackOutcome rollback = result.RolledBack && result.Rollback is NetTillerRollbackOutcome.NotNeeded ? NetTillerRollbackOutcome.RolledBack : result.Rollback;
					bool rollbackAttempted = result.RollbackAttempted || result.RolledBack || rollback == NetTillerRollbackOutcome.RolledBack || result.RollbackError is not null;
					return Reject("The device rejected the configuration.", ConfigPushStepKind.ApplyRejected, rollbackAttempted, rollback, result.LinesSent, result.RetainedLineCount);
				}

				if (_change.CommitAfter && !result.Committed)
				{
					// The lines were accepted but nothing says the commit happened: never assume it did.
					return Unconfirmed("The device accepted the configuration but did not confirm the commit.");
				}

				_committed = _change.CommitAfter;
				return new ConfigPushStepResult(ConfigPushStepKind.Succeeded);
			}
			catch (DurableTaskFailedException exception)
			{
				return FaultOrUnconfirmed(exception);
			}
		}

		private async Task<ConfigPushStepResult> VerifyAsync()
		{
			ConfigVerifyV2 verify = _change.Verify!;
			_verifyStart ??= _context.CurrentUtcDateTime;
			int attempt = _verifyAttempts++;

			try
			{
				DeviceCommandBatchResultV2 batch = await NetTillerOrchestrationSupport.RepeatOwnReadAsync(_context, _input.Retry, () => _readCommands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(verify.Commands, _connection) { ReadTimeout = verify.ReadTimeout, Intent = DeviceCommandIntent.ReadOnly })).ConfigureAwait(true);
				TimeSpan elapsed = _context.CurrentUtcDateTime - _verifyStart.Value;
				if (!batch.AllSucceeded())
				{
					DeviceCommandResultV2? failed = NetTillerOrchestrationSupport.FirstFailure(batch);
					return Fault(failed?.ErrorCode, "A verification command failed.", failed is null ? null : NetTillerOrchestrationSupport.IsRetriable(failed)) with { Attempt = attempt, Elapsed = elapsed };
				}

				PatternVerdict verdict = PatternEvaluator.Evaluate(JoinOutputs(batch), verify.ExpectPatterns, verify.ForbidPatterns, outputIncomplete: AnyOutputCut(batch));
				if (verdict.Unverifiable)
				{
					// A cut output cannot be judged, and checking again with the same limit cannot change that: stop at once, non-retriable.
					return Fault(DeviceErrorCodes.UNSUPPORTED, VERIFY_OUTPUT_CUT_MESSAGE, isRetriable: false) with { Attempt = attempt, Elapsed = elapsed };
				}

				ConfigPushStepKind kind = verdict.Passed ? ConfigPushStepKind.Succeeded : ConfigPushStepKind.VerifyMismatch;
				_lastError = verdict.Passed ? _lastError : NetTillerOrchestrationSupport.Bound($"Verification did not pass. {verdict.Reason}");
				return new ConfigPushStepResult(kind, Attempt: attempt, Elapsed: elapsed);
			}
			catch (DurableTaskFailedException exception)
			{
				// The verification only reads: a pattern that ran out of match time is checked again like any other transient failure, and is never a pass.
				return Fault(exception) with { Attempt = attempt, Elapsed = _context.CurrentUtcDateTime - _verifyStart.Value, IsRetriable = !NetTillerFailure.IsNonRetriable(exception) || NetTillerOrchestrationSupport.IsRepeatableRead(exception) };
			}
		}

		private async Task<ConfigPushStepResult> RollbackAsync()
		{
			// The change is already committed when verification fails, so on a commit-model platform the rollback is a change of its own that must be committed.
			DeviceConfigRequestV2 request = new(_change.RollbackCommands!, _connection)
			{
				Options = _applyOptions,
				ErrorPattern = _change.ErrorPattern,
				ReadTimeout = _change.ReadTimeout,
				CommitTimeout = _commitTimeout,
			};

			try
			{
				DeviceConfigResultV2 result = await _changeConfig.SendConfigV2Async(request).ConfigureAwait(true);
				if (!result.Applied || result.ErrorDetected)
				{
					return Fault(DeviceErrorCodes.CONFIG_REJECTED, "The device rejected the rollback.", isRetriable: false);
				}

				return _change.CommitAfter && !result.Committed
					? Unconfirmed("The device accepted the rollback but did not confirm the commit.", keepLastError: true)
					: new ConfigPushStepResult(ConfigPushStepKind.Succeeded);
			}
			catch (DurableTaskFailedException exception)
			{
				return FaultOrUnconfirmed(exception, keepLastError: true);
			}
		}

		private async Task<ConfigPushStepResult> ReconcileAsync(bool afterApply)
		{
			// One read of the device after a commit that was not confirmed. The read-only clients retry transient failures; a read that still
			// fails leaves the state unknown, and the planner decides whether to look again.
			_reconciled = true;
			_reconcileSha256 = null;
			_reconcileStart ??= _context.CurrentUtcDateTime;
			int attempt = _reconcileAttempts++;

			try
			{
				if (_beforeSha256 is not null)
				{
					DeviceConfigSnapshotV2 snapshot = await _readConfig.GetConfigV2Async(new DeviceGetConfigRequestV2(_connection)).ConfigureAwait(true);
					_reconcileSha256 = snapshot.Sha256;
					if (string.Equals(snapshot.Sha256, _beforeSha256, StringComparison.OrdinalIgnoreCase))
					{
						return ReconcileResult(ConfigPushStepKind.StateUnchanged, attempt);
					}
				}

				// Only the verification can tell whether a configuration that is not the old one is the change; a rollback has nothing to verify.
				if (!afterApply || _change.Verify is not { } verify)
				{
					return ReconcileResult(ConfigPushStepKind.StateUnproven, attempt);
				}

				_verifyAttempts++;
				DeviceCommandBatchResultV2 batch = await _readCommands.SendCommandsV2Async(new DeviceCommandBatchRequestV2(verify.Commands, _connection) { ReadTimeout = verify.ReadTimeout, Intent = DeviceCommandIntent.ReadOnly }).ConfigureAwait(true);
				if (!batch.AllSucceeded())
				{
					return ReconcileResult(ConfigPushStepKind.StateUnproven, attempt);
				}

				// A verification that could not be judged (its output was cut) proves nothing about the commit, exactly like one that did not pass.
				PatternVerdict verdict = PatternEvaluator.Evaluate(JoinOutputs(batch), verify.ExpectPatterns, verify.ForbidPatterns, outputIncomplete: AnyOutputCut(batch));
				if (!verdict.Passed)
				{
					return ReconcileResult(ConfigPushStepKind.StateUnproven, attempt);
				}

				_committed = true;
				return ReconcileResult(ConfigPushStepKind.StateApplied, attempt);
			}
			catch (DurableTaskFailedException)
			{
				return ReconcileResult(ConfigPushStepKind.StateUnreadable, attempt);
			}
		}

		private async Task<ConfigPushStepResult> SaveAsync()
		{
			try
			{
				DeviceConfigSaveResultV2 result = await _changeConfig.SaveConfigV2Async(new DeviceConfigSaveRequestV2(_connection)).ConfigureAwait(true);
				return result.Saved
					? new ConfigPushStepResult(ConfigPushStepKind.Succeeded)
					: Fault(DeviceErrorCodes.UNKNOWN, "The device did not confirm that the configuration was saved.", isRetriable: false);
			}
			catch (DurableTaskFailedException exception)
			{
				return Fault(exception);
			}
		}

		private async Task<string?> TryReadHashAsync()
		{
			try
			{
				// One attempt only: the outcome is already decided, so a slow or absent device must not delay it.
				INetTillerConfigActivities activities = NetTillerOrchestrationSupport.CreateChangeActivities(_context, _input.Target);
				DeviceConfigSnapshotV2 snapshot = await activities.GetConfigV2Async(new DeviceGetConfigRequestV2(_connection)).ConfigureAwait(true);
				return snapshot.Sha256;
			}
			catch (DurableTaskFailedException)
			{
				return null;
			}
		}

		private ConfigPushStepResult Fault(DurableTaskFailedException exception)
		{
			(string code, string message) = NetTillerOrchestrationSupport.Describe(exception);
			return Fault(code, message, !NetTillerFailure.IsNonRetriable(exception));
		}

		// A commit that the device did not confirm is not a failure to act on: the change may be in effect, so it goes to the read-back.
		private ConfigPushStepResult FaultOrUnconfirmed(DurableTaskFailedException exception, bool keepLastError = false)
		{
			(string code, string message) = NetTillerOrchestrationSupport.Describe(exception);

			// The apply activity reports the rollback it ran in its own session, and whether the device may hold part of the change, in the reason of its
			// failure; that is where the flags come from. A failure that carries no code of the activity (nothing of it ran, or the worker was lost) says nothing about the device: it may have
			// been changed before the failure, so the state is unknown rather than untouched.
			if (code == DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)
			{
				return Unconfirmed(message, keepLastError);
			}

			NetTillerRollbackOutcome rollback = NetTillerFailure.TryGetCode(exception, out _) ? NetTillerFailure.GetRollbackOutcome(exception) : NetTillerRollbackOutcome.Unknown;
			return Fault(code, message, !NetTillerFailure.IsNonRetriable(exception)) with
			{
				RollbackAttempted = NetTillerFailure.IsRollbackAttempted(exception),
				PartiallyApplied = NetTillerFailure.IsPartiallyApplied(exception),
				Rollback = rollback,
			};
		}

		private static string JoinOutputs(DeviceCommandBatchResultV2 batch)
			=> string.Join('\n', batch.Results.Select(static result => result.Output ?? string.Empty));

		// A cut output (capped, or dropped by the batch budget) is flagged by the activity; a result that was suppressed on request is not cut.
		private static bool AnyOutputCut(DeviceCommandBatchResultV2 batch)
			=> batch.Results.Any(static result => result.OutputTruncated);

		// The error of a result is the reason of a rollback (the verification failure) unless the rollback fails on its own, so an unconfirmed rollback commit keeps it.
		private ConfigPushStepResult Unconfirmed(string message, bool keepLastError = false)
		{
			if (!keepLastError)
			{
				_lastError = message;
			}

			return new ConfigPushStepResult(ConfigPushStepKind.CommitUnknown, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN);
		}

		private ConfigPushStepResult ReconcileResult(ConfigPushStepKind kind, int attempt)
			=> new(kind, Attempt: attempt, Elapsed: _context.CurrentUtcDateTime - _reconcileStart!.Value);

		// The failure texts of the two read-back outcomes are fixed: the activity's own message describes the commit, not what the read-back found. A failed push that leaves the device in an unknown state
		// says so first, so that the advice survives the bound on the text.
		private string DescribeEnd(ConfigPushDecision decision)
		{
			string text = decision.Outcome switch
			{
				ConfigPushOutcome.NotApplied => "The device did not confirm the commit, and reading it back showed that the change was not applied.",
				ConfigPushOutcome.Unknown => "The device did not confirm the commit, and reading it back does not show whether the change is in effect. Review the device before sending the change again.",
				_ => _lastError ?? $"The push ended with {decision.ErrorCode}.",
			};

			return decision.Outcome is ConfigPushOutcome.Failed && decision.Rollback == NetTillerRollbackOutcome.Unknown
				? $"{UNKNOWN_STATE_ADVICE} {text}"
				: text;
		}

		private ConfigPushStepResult Fault(string? code, string message, bool? isRetriable = null)
		{
			_lastError = message;
			return new ConfigPushStepResult(ConfigPushStepKind.Faulted, code ?? DeviceErrorCodes.UNKNOWN, IsRetriable: isRetriable);
		}

		private ConfigPushStepResult Reject(string message, ConfigPushStepKind kind, bool rollbackAttempted = false, NetTillerRollbackOutcome rollback = NetTillerRollbackOutcome.NotNeeded, int linesSent = 0, int? retainedLineCount = null)
		{
			_lastError = message;
			return new ConfigPushStepResult(kind, RollbackAttempted: rollbackAttempted, RolledBack: rollback == NetTillerRollbackOutcome.RolledBack, LinesSent: linesSent, RetainedLineCount: retainedLineCount, Rollback: rollback);
		}
	}
}
