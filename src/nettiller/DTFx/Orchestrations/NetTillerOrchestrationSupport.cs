// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Provides the helpers shared by the NetTiller orchestrations: activity clients, failure mapping, and input checks.
/// </summary>
/// <remarks>
/// <para>
/// <b>Determinism rules for every orchestration body in this project</b> (an orchestration body is re-executed from the
/// start on every replay, and must take the same decisions every time):
/// </para>
/// <list type="bullet">
///   <item>Read time only from the orchestration context (<c>CurrentUtcDateTime</c>), wait only with its durable timers,
///   and create identifiers only with its <c>NewGuid</c>. Never use the system clock, random numbers, thread sleeps or
///   delays, I/O, environment variables, or static mutable state.</item>
///   <item>Emit no metrics or log lines from a body: they would be repeated on every replay. Activities carry the
///   telemetry; a body that needs to emit must check <c>IsReplaying</c> first.</item>
///   <item>Never use a <c>TaskCompletionSource</c> created with asynchronous continuations, or any other continuation
///   that runs on the thread pool, inside a body.</item>
///   <item>Await with <c>ConfigureAwait(true)</c>, which keeps the durable-task synchronization context.</item>
///   <item>Catch specific exceptions only: activity failures arrive as the task-failed exception and child orchestration
///   failures as the sub-orchestration-failed exception (both carry the <c>[NT:Code]</c> reason).</item>
///   <item>Keep per-device history small and continue as new when a loop can grow; a behavior change is a new
///   orchestration version, with the old one still registered while instances are in flight.</item>
/// </list>
/// </remarks>
internal static class NetTillerOrchestrationSupport
{
	/// <summary>The port reported for a target that names none, when a result has to be synthesized from a failure: zero, the way an activity reports a port that is not resolved.</summary>
	/// <remarks>The port a call would have used is decided by the session protocol of the credential domain (see <c>IDeviceEndpointResolver</c>), which an orchestration body cannot ask, so the body states no port of its own.</remarks>
	internal const int UNRESOLVED_PORT = 0;

	/// <summary>The longest failure message that is kept, in characters.</summary>
	internal const int MAX_ERROR_LENGTH = 512;

	/// <summary>
	/// Throws when an input check reported a problem.
	/// </summary>
	/// <param name="problems">The problems from a method of <see cref="OrchestrationInputValidation"/>; empty when the input is valid.</param>
	/// <param name="paramName">The name of the input parameter.</param>
	/// <exception cref="ArgumentException"><paramref name="problems"/> is not empty; the message joins every problem (see <see cref="DeviceRequestValidation.Join"/>).</exception>
	public static void Require(IReadOnlyList<string> problems, string paramName)
	{
		ArgumentNullException.ThrowIfNull(problems);
		if (problems.Count > 0)
		{
			throw new ArgumentException(DeviceRequestValidation.Join(problems), paramName);
		}
	}

	/// <summary>
	/// Builds the credential-free connection override for a target.
	/// </summary>
	/// <param name="target">The target.</param>
	/// <returns>An override carrying the host, port, device type, and Enter sequence only.</returns>
	public static DeviceConnectionOverrideV2 ToConnection(DeviceTargetV2 target)
	{
		ArgumentNullException.ThrowIfNull(target);
		return new DeviceConnectionOverrideV2(target.Host, target.Port, target.DeviceType) { EnterSequence = target.EnterSequence };
	}

	/// <summary>
	/// Creates the client for the command activities, retrying transient failures of these read-only calls.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="target">The device; its service key selects the credential domain.</param>
	/// <param name="retry">The retry policy, or <see langword="null"/> for the default.</param>
	/// <returns>The activity client.</returns>
	public static INetTillerCommandActivities CreateCommandActivities(EOrchestrationContext context, DeviceTargetV2 target, DeviceRetryPolicyV2? retry)
		=> CreateReadOnlyClient<INetTillerCommandActivities>(context, target, retry);

	/// <summary>
	/// Creates the client for the configuration activities, retrying transient failures of the read-only calls.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="target">The device; its service key selects the credential domain.</param>
	/// <param name="retry">The retry policy, or <see langword="null"/> for the default.</param>
	/// <returns>The activity client. Use it only for <c>Config/Get</c>; use <see cref="CreateChangeActivities"/> for changes.</returns>
	public static INetTillerConfigActivities CreateConfigReader(EOrchestrationContext context, DeviceTargetV2 target, DeviceRetryPolicyV2? retry)
		=> CreateReadOnlyClient<INetTillerConfigActivities>(context, target, retry);

	/// <summary>
	/// Creates the client for the activities that change a device, which an orchestration never retries.
	/// </summary>
	/// <param name="context">The orchestration context.</param>
	/// <param name="target">The device; its service key selects the credential domain.</param>
	/// <returns>The activity client.</returns>
	public static INetTillerConfigActivities CreateChangeActivities(EOrchestrationContext context, DeviceTargetV2 target)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(target);
		return context.CreateClient<INetTillerConfigActivities>(target.ServiceKey);
	}

	/// <summary>
	/// Creates the retry options for read-only activities.
	/// </summary>
	/// <param name="policy">The policy, or <see langword="null"/> for the default.</param>
	/// <returns>Options that retry every failure except a non-retriable <c>[NT:Code]</c>, or <see langword="null"/> when the policy allows a single attempt.</returns>
	public static RetryOptions? CreateRetryOptions(DeviceRetryPolicyV2? policy)
	{
		DeviceRetryPolicyV2 effective = policy ?? new DeviceRetryPolicyV2();
		if (effective.MaxAttempts <= 1)
		{
			return null;
		}

		return new RetryOptions(effective.FirstInterval, effective.MaxAttempts)
		{
			BackoffCoefficient = effective.BackoffCoefficient,
			MaxRetryInterval = effective.MaxInterval,
			Handle = static exception => !NetTillerFailure.IsNonRetriable(exception),
		};
	}

	/// <summary>
	/// Makes a read that the orchestration makes for itself (the guard check and the verification of a push, the port reads of the port-down orchestration) and makes it again after a pattern of it ran out of match time or its reply came back incomplete.
	/// </summary>
	/// <typeparam name="T">The type of the result of the read.</typeparam>
	/// <param name="context">The orchestration context, whose durable timers hold the waits.</param>
	/// <param name="retry">The retry policy of the read-only calls, which bounds the repeats and gives the waits, or <see langword="null"/> for the default.</param>
	/// <param name="read">The read. Its commands only read: a command list of the caller does not go through this method.</param>
	/// <returns>The result of the first read that did not fail that way.</returns>
	/// <remarks>
	/// The retry of the client repeats neither <see cref="DeviceErrorCodes.PATTERN_TIMEOUT"/> nor <see cref="DeviceErrorCodes.READ_INCOMPLETE"/>, because the same failure after something that changed the device must not be repeated; a read changes nothing, so it is repeated here (the reads are also declared
	/// as reads to the activity, which reports most of their failures with retriable codes), up to
	/// <see cref="DeviceRetryPolicyV2.MaxAttempts"/> reads in all. The failure of the last read is thrown, and a failed read is never taken for a result. Every other failure is the client's to retry and passes through.
	/// </remarks>
	public static async Task<T> RepeatOwnReadAsync<T>(EOrchestrationContext context, DeviceRetryPolicyV2? retry, Func<Task<T>> read)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(read);

		DeviceRetryPolicyV2 effective = retry ?? new DeviceRetryPolicyV2();
		for (int attempt = 1; ; attempt++)
		{
			try
			{
				return await read().ConfigureAwait(true);
			}
			catch (DurableTaskFailedException exception) when (attempt < effective.MaxAttempts && IsRepeatableRead(exception))
			{
				BackoffSchedule waits = new(effective.FirstInterval, effective.BackoffCoefficient, effective.MaxInterval);
				await context.CreateTimer(context.CurrentUtcDateTime + waits.DelayForAttempt(attempt - 1), true).ConfigureAwait(true);
			}
		}
	}

	/// <summary>
	/// Decides whether a failure of a read that only reads is one that the client's retry does not repeat but that can be made again: a pattern of the driver or of the prompt that ran out of match time, a reply that came back incomplete, or a timeout, a lost
	/// connection, a lost prompt, a failed parse or an unknown failure that an activity reports as coming after a change although the orchestration's own read changes nothing (an input persisted without the read intent). The decision reads the code of the failure only, so a replay decides the same way.
	/// </summary>
	/// <param name="exception">The failure.</param>
	/// <returns>
	/// <see langword="true"/> for <see cref="DeviceErrorCodes.PATTERN_TIMEOUT"/>, <see cref="DeviceErrorCodes.READ_INCOMPLETE"/>, <see cref="DeviceErrorCodes.TIMEOUT_AFTER_CHANGE"/>, <see cref="DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE"/>,
	/// <see cref="DeviceErrorCodes.PROMPT_LOST_AFTER_CHANGE"/>, <see cref="DeviceErrorCodes.PARSE_FAILED_AFTER_CHANGE"/> and <see cref="DeviceErrorCodes.UNKNOWN_AFTER_CHANGE"/>.
	/// </returns>
	public static bool IsRepeatableRead(Exception exception)
		=> NetTillerFailure.TryGetCode(exception, out string? code) && code
			is DeviceErrorCodes.PATTERN_TIMEOUT
			or DeviceErrorCodes.READ_INCOMPLETE
			or DeviceErrorCodes.TIMEOUT_AFTER_CHANGE
			or DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE
			or DeviceErrorCodes.PROMPT_LOST_AFTER_CHANGE
			or DeviceErrorCodes.PARSE_FAILED_AFTER_CHANGE
			or DeviceErrorCodes.UNKNOWN_AFTER_CHANGE;

	/// <summary>
	/// Reads the error code and a bounded message from a failed activity or child orchestration.
	/// </summary>
	/// <param name="exception">The failure.</param>
	/// <returns>The <see cref="DeviceErrorCodes"/> value (<see cref="DeviceErrorCodes.UNKNOWN"/> when the failure carries none) and the message.</returns>
	public static (string Code, string Message) Describe(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		string code = NetTillerFailure.TryGetCode(exception, out string? found) ? found : DeviceErrorCodes.UNKNOWN;
		return (code, Bound(exception.Message));
	}

	/// <summary>
	/// Cuts a message to <see cref="MAX_ERROR_LENGTH"/> characters.
	/// </summary>
	/// <param name="message">The message.</param>
	/// <returns>The message, shortened when necessary.</returns>
	public static string Bound(string? message)
		=> message is null ? string.Empty : message.Length <= MAX_ERROR_LENGTH ? message : message[..MAX_ERROR_LENGTH];

	/// <summary>
	/// Reads the code of a failed child orchestration.
	/// </summary>
	/// <param name="exception">The child failure.</param>
	/// <returns>The <see cref="DeviceErrorCodes"/> value, or <see cref="DeviceErrorCodes.UNKNOWN"/>.</returns>
	public static string CodeOf(SubOrchestrationFailedException exception)
		=> NetTillerFailure.TryGetCode(exception, out string? code) ? code : DeviceErrorCodes.UNKNOWN;

	/// <summary>
	/// Finds the first failed command in a batch.
	/// </summary>
	/// <param name="batch">The batch result.</param>
	/// <returns>The first command whose result reports a failure, or <see langword="null"/> when every command succeeded.</returns>
	public static DeviceCommandResultV2? FirstFailure(DeviceCommandBatchResultV2 batch)
	{
		ArgumentNullException.ThrowIfNull(batch);
		return batch.Results.FirstOrDefault(static result => !result.IsSuccess());
	}

	/// <summary>
	/// Finds the error code of the first failed command in a batch.
	/// </summary>
	/// <param name="batch">The batch result.</param>
	/// <returns>The code of the first failed command, or <see cref="DeviceErrorCodes.UNKNOWN"/> when none carries one.</returns>
	public static string FirstFailureCode(DeviceCommandBatchResultV2 batch)
		=> FirstFailure(batch)?.ErrorCode ?? DeviceErrorCodes.UNKNOWN;

	/// <summary>
	/// Decides whether the failure that a result of an activity reports can succeed when repeated.
	/// </summary>
	/// <param name="isRetriable">The result's <c>IsRetriable</c>: the activity's own classification of the failure, or <see langword="null"/> when it made none.</param>
	/// <param name="kind">The result's <c>FailureKind</c>, or <see langword="null"/> when the failure did not come from the library.</param>
	/// <param name="errorCode">The result's <see cref="DeviceErrorCodes"/> value.</param>
	/// <returns>
	/// The activity's <paramref name="isRetriable"/> when it reported one, except for a failure of the library that no category covers (<see cref="DeviceFailureKind.Unknown"/>), which the library does not
	/// call retriable and the orchestrations do (they retry what they cannot classify); otherwise whether <paramref name="errorCode"/> is not one that a retry cannot fix
	/// (<see cref="NetTillerFailure.IsNonRetriableCode"/>, the rule of the retrying clients). Nothing here reads a message.
	/// </returns>
	public static bool IsRetriable(bool? isRetriable, DeviceFailureKind? kind, string? errorCode)
		=> isRetriable is { } reported && kind is not DeviceFailureKind.Unknown
			? reported
			: !NetTillerFailure.IsNonRetriableCode(errorCode);

	/// <summary>
	/// Decides whether the failure of a probe can succeed when the probe is repeated.
	/// </summary>
	/// <param name="probe">The probe result.</param>
	/// <returns>The answer of <see cref="IsRetriable(bool?, DeviceFailureKind?, string?)"/> for the probe's failure data.</returns>
	public static bool IsRetriable(DeviceProbeResultV2 probe)
	{
		ArgumentNullException.ThrowIfNull(probe);
		return IsRetriable(probe.IsRetriable, probe.FailureKind, probe.ErrorCode);
	}

	/// <summary>
	/// Decides whether the failure of a command can succeed when the command is repeated.
	/// </summary>
	/// <param name="result">The command result.</param>
	/// <returns>The answer of <see cref="IsRetriable(bool?, DeviceFailureKind?, string?)"/> for the command's failure data.</returns>
	public static bool IsRetriable(DeviceCommandResultV2 result)
	{
		ArgumentNullException.ThrowIfNull(result);
		return IsRetriable(result.IsRetriable, result.FailureKind, result.ErrorCode);
	}

	private static T CreateReadOnlyClient<T>(EOrchestrationContext context, DeviceTargetV2 target, DeviceRetryPolicyV2? retry)
		where T : class
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(target);

		RetryOptions? options = CreateRetryOptions(retry);
		return options is null
			? context.CreateClient<T>(target.ServiceKey)
			: context.CreateRetryableClient<T>(options, target.ServiceKey);
	}
}
