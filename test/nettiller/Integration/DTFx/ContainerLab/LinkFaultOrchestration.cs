// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The input of <see cref="LinkFaultOrchestration"/>: the device that CAUSES the fault (its port is disabled and later enabled again), the device that SEES the effect (its port is diagnosed and bounced) and the timings.
/// </summary>
/// <param name="Cause">The device whose port is disabled (device A).</param>
/// <param name="Disable">The change that disables the port of <paramref name="Cause"/>.</param>
/// <param name="Enable">The change that enables the port of <paramref name="Cause"/> again.</param>
/// <param name="Effect">The device on the other end of the link (device B), whose port loses carrier.</param>
/// <param name="EffectInterface">The name of the port of <paramref name="Effect"/>, as its CLI spells it.</param>
internal sealed record LinkFaultInput(DeviceTargetV2 Cause, ConfigChangeV2 Disable, ConfigChangeV2 Enable, DeviceTargetV2 Effect, string EffectInterface) : BaseInput
{
	/// <summary>Gets a value indicating whether the cause is put right while the effect device bounces its port. <see langword="false"/> leaves the port of the cause disabled (the <c>StillDown</c> case).</summary>
	public bool RestoreCause { get; init; } = true;

	/// <summary>Gets the allow patterns of the port-down run (the <c>linux</c> profile bounces nothing without one).</summary>
	public IReadOnlyList<string>? AllowPatterns { get; init; }

	/// <summary>Gets the delay between the shutdown and the no-shutdown of the bounce; the cause has this long to come back.</summary>
	public TimeSpan BounceDelay { get; init; } = TimeSpan.FromSeconds(20);

	/// <summary>Gets how long the port-down run polls for carrier after the bounce.</summary>
	public TimeSpan RecoveryTimeout { get; init; } = TimeSpan.FromSeconds(60);

	/// <summary>Gets the delay between the recovery polls.</summary>
	public TimeSpan RecoveryInterval { get; init; } = TimeSpan.FromSeconds(3);

	/// <summary>Gets how long the port must stay up after it recovered. The orchestration's own default is 30 s, which would dominate the test; a few seconds still prove the port is stable.</summary>
	public TimeSpan StabilizationPeriod { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets how long the cause waits for the external <see cref="LinkFaultOrchestration.RESTORE_EVENT"/> before it enables the port anyway (so a test that never raises it still leaves the lab whole).</summary>
	public TimeSpan EventTimeout { get; init; } = TimeSpan.FromSeconds(240);

	/// <summary>Gets the most times the effect device is diagnosed while it has not yet reported <see cref="PortState.OperDown"/> (the carrier loss of some vendors lags the commit of the cause).</summary>
	public int DiagnoseAttempts { get; init; } = 5;

	/// <summary>Gets the durable-timer delay between two diagnoses.</summary>
	public TimeSpan DiagnoseInterval { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>What <see cref="LinkFaultOrchestration"/> did, step by step.</summary>
/// <param name="Disabled">The result of the push that disabled the port of the cause.</param>
internal sealed record LinkFaultResult(ConfigPushResultV2 Disabled) : BaseResult
{
	/// <summary>Gets the last diagnose-only <c>Port/Down</c> run on the effect device, or <see langword="null"/> when the cause could not be disabled.</summary>
	public PortDownResultV2? Diagnosed { get; init; }

	/// <summary>Gets how many diagnose-only runs it took until the effect device reported its port down.</summary>
	public int DiagnoseAttempts { get; init; }

	/// <summary>Gets the diagnose-and-remediate <c>Port/Down</c> run on the effect device, or <see langword="null"/> when the cause could not be disabled.</summary>
	public PortDownResultV2? Remediated { get; init; }

	/// <summary>Gets the result of the push that enabled the port of the cause again, or <see langword="null"/> when the cause was left disabled.</summary>
	public ConfigPushResultV2? Enabled { get; init; }

	/// <summary>Gets a value indicating whether the external restore event arrived before its timeout.</summary>
	public bool EventReceived { get; init; }

	/// <summary>Gets a value indicating whether the cause enabled its port because the event timeout ran out and not because the event arrived.</summary>
	public bool EventTimedOut { get; init; }
}

/// <summary>
/// A test-only PARENT orchestration for the cross-vendor link tests. It schedules the REAL <c>NetTiller/Config/Push</c> and <c>NetTiller/Port/Down</c> orchestrations by name, as
/// <c>PortDownOrchestration</c> schedules its own pushes: ① push "disable the port" on the cause (device A), so the device on the other end of the link (B) loses carrier; ② diagnose B with <c>Port/Down</c>
/// (Diagnose) until it reports <see cref="PortState.OperDown"/>; ③ run <c>Port/Down</c> with remediation on B and, at the same time, on a different device (A), wait for an external event and then push "enable
/// the port". The event is raised by the test once B's SHUTDOWN push has finished, so A comes back while B waits out its bounce delay; a fixed timer could not know when B's first push is done, and an A that
/// came back before B's first status read would turn the whole run into <c>AlreadyUp</c>.
/// </summary>
/// <remarks>
/// <para>
/// The body is deterministic: durable timers only, children with fixed instance ids derived from the parent's. A and B are different devices, so no device sees two sessions at once.
/// </para>
/// <para>
/// A test-only orchestration receives an external event by overriding <c>OnEvent</c> (<c>OrchestrationBase</c> hands events to it) and awaiting a task completion source with
/// <c>ConfigureAwait(true)</c>. The <c>WaitForEventAsync</c> extension of the Durable Task worker library listens on a context event that <c>OrchestrationBase</c> never raises, so it would wait forever.
/// The wait is raced against a durable timer (cancelled when the event wins), so a test that never raises the event still ends.
/// </para>
/// </remarks>
[Orchestration(Name = NAME, Version = VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class LinkFaultOrchestration : OrchestrationBase<LinkFaultInput, LinkFaultResult>
{
	/// <summary>The orchestration name.</summary>
	public const string NAME = "NetTillerTest/LinkFault";

	/// <summary>The orchestration version.</summary>
	public const string VERSION = "V1";

	/// <summary>The name of the external event that lets the cause come back.</summary>
	public const string RESTORE_EVENT = "restore";

	/// <summary>The suffix of the instance id of the child that disables the port of the cause (the full id is the parent's, an underscore and this).</summary>
	public const string CAUSE_DOWN_SUFFIX = "a-down";

	/// <summary>The suffix of the instance id of the child that enables the port of the cause again.</summary>
	public const string CAUSE_UP_SUFFIX = "a-up";

	/// <summary>The suffix of the instance id of the diagnose-and-remediate run on the effect device.</summary>
	public const string EFFECT_FIX_SUFFIX = "b-fix";

	/// <summary>The suffix of the instance id of the diagnose-only runs on the effect device (followed by the attempt number).</summary>
	public const string EFFECT_DIAGNOSE_SUFFIX = "b-diag";

	private readonly TaskCompletionSource<string> _restore = new();

	/// <summary>Receives the external events: <see cref="RESTORE_EVENT"/> lets the cause come back.</summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="name">The event name.</param>
	/// <param name="input">The event payload.</param>
	public override void OnEvent(OrchestrationContext context, string name, string input)
	{
		if (name == RESTORE_EVENT)
		{
			_ = _restore.TrySetResult(input);
		}
	}

	/// <inheritdoc/>
	protected override async Task<LinkFaultResult> ExecuteAsync(EOrchestrationContext context, LinkFaultInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		string id = context.BaseContext.OrchestrationInstance.InstanceId;

		// ① Disable the port of the cause.
		ConfigPushResultV2 disabled = await PushAsync(context, $"{id}_{CAUSE_DOWN_SUFFIX}", input.Cause, input.Disable).ConfigureAwait(true);
		LinkFaultResult result = new(disabled);
		if (disabled.Outcome is not (ConfigPushOutcome.Applied or ConfigPushOutcome.AlreadyApplied))
		{
			return result;
		}

		// ② Diagnose the effect device until it sees the carrier loss (bounded; the attempts are part of the result).
		PortDownResultV2 diagnosed;
		int attempt = 0;
		while (true)
		{
			attempt++;
			diagnosed = await PortDownAsync(context, $"{id}_{EFFECT_DIAGNOSE_SUFFIX}{attempt}", input, PortDownActions.Diagnose).ConfigureAwait(true);
			if (diagnosed.Interfaces is [{ InitialState: PortState.OperDown }] || attempt >= Math.Max(1, input.DiagnoseAttempts))
			{
				break;
			}

			await context.CreateTimer(context.CurrentUtcDateTime + input.DiagnoseInterval, true).ConfigureAwait(true);
		}

		result = result with { Diagnosed = diagnosed, DiagnoseAttempts = attempt };

		// ③ The effect device bounces its port while, on a different device, the cause waits for the event and comes back.
		Task<PortDownResultV2> remediate = PortDownAsync(context, $"{id}_{EFFECT_FIX_SUFFIX}", input, PortDownActions.DiagnoseAndRemediate);
		Task<(ConfigPushResultV2? Enabled, bool Received, bool TimedOut)> restore = input.RestoreCause
			? RestoreCauseAsync(context, id, input)
			: Task.FromResult<(ConfigPushResultV2?, bool, bool)>((null, false, false));
		await Task.WhenAll(remediate, restore).ConfigureAwait(true);

		(ConfigPushResultV2? enabled, bool received, bool timedOut) = await restore.ConfigureAwait(true);
		return result with { Remediated = await remediate.ConfigureAwait(true), Enabled = enabled, EventReceived = received, EventTimedOut = timedOut };
	}

	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "A deterministic orchestration must not await a non-durable task, and Cancel completes synchronously; it only cancels the durable timer.")]
	private async Task<(ConfigPushResultV2? Enabled, bool Received, bool TimedOut)> RestoreCauseAsync(EOrchestrationContext context, string id, LinkFaultInput input)
	{
		using CancellationTokenSource cancelTimer = new();
		Task<bool> timeout = context.BaseContext.CreateTimer(context.CurrentUtcDateTime + input.EventTimeout, true, cancelTimer.Token);
		Task finished = await Task.WhenAny(_restore.Task, timeout).ConfigureAwait(true);
		bool received = ReferenceEquals(finished, _restore.Task);
		if (received)
		{
			cancelTimer.Cancel();
		}

		ConfigPushResultV2 enabled = await PushAsync(context, $"{id}_{CAUSE_UP_SUFFIX}", input.Cause, input.Enable).ConfigureAwait(true);
		return (enabled, received, !received);
	}

	private static async Task<ConfigPushResultV2> PushAsync(EOrchestrationContext context, string instanceId, DeviceTargetV2 target, ConfigChangeV2 change)
	{
		try
		{
			return await context.CreateSubOrchestrationInstance<ConfigPushResultV2>(
				NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME,
				NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION,
				instanceId,
				new ConfigPushInputV2(target, change)).ConfigureAwait(true);
		}
		catch (SubOrchestrationFailedException exception)
		{
			// Copied from NetTillerOrchestrationSupport (internal): a faulted child leaves the device's state unconfirmed, the same as the push orchestration's own Unknown outcome.
			string code = NetTillerFailure.TryGetCode(exception, out string? found) ? found : DeviceErrorCodes.UNKNOWN;
			return new ConfigPushResultV2(target.Name, ConfigPushOutcome.Unknown) { ErrorCode = code, Error = exception.Message };
		}
	}

	private static async Task<PortDownResultV2> PortDownAsync(EOrchestrationContext context, string instanceId, LinkFaultInput input, PortDownActions actions)
	{
		PortDownInputV2 portDown = new(input.Effect, [input.EffectInterface])
		{
			Actions = actions,
			AllowPatterns = input.AllowPatterns,
			HoldDown = TimeSpan.Zero,
			BounceDelay = input.BounceDelay,
			MaxBounceAttempts = 1,
			RecoveryTimeout = input.RecoveryTimeout,
			RecoveryInterval = input.RecoveryInterval,
			StabilizationPeriod = input.StabilizationPeriod,
		};

		try
		{
			return await context.CreateSubOrchestrationInstance<PortDownResultV2>(
				NetTillerDTFxConstants.ORCH_PORT_DOWN_NAME,
				NetTillerDTFxConstants.ORCH_PORT_DOWN_VERSION,
				instanceId,
				portDown).ConfigureAwait(true);
		}
		catch (SubOrchestrationFailedException exception)
		{
			string code = NetTillerFailure.TryGetCode(exception, out string? found) ? found : DeviceErrorCodes.UNKNOWN;
			return new PortDownResultV2(input.Effect.Name, DeviceOutcome.Failed) { ErrorCode = code, Error = exception.Message };
		}
	}
}
