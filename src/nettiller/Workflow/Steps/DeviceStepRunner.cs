// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Steps.Internal;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Runs the steps that a package contributes the way NetTiller runs its own: under a deadline, with failures mapped to <c>[NT:Code]</c> reasons, secrets scrubbed, and the step metered and traced.
/// </summary>
/// <remarks>
/// <para>
/// A runner belongs to one registration (see <see cref="ContributedStepsWorkerBuilderExtensions.AddContributedSteps{TSteps}"/>) and to one resolution of its steps: it holds the options and the secrets that were read when the steps
/// were resolved, so a package must not keep it beyond the step instance it was given to. It only runs the steps that the registration contributed, each under the operation that the name of the step derives
/// (<c>Sample/Echo</c> is metered as <c>sample.echo</c>, in the instruments <c>step.nettiller.sample.echo.*</c>).
/// </para>
/// <para>
/// <b>What it guarantees.</b> For work that is run through <see cref="RunAsync"/>: the deadline of <see cref="DeviceStepRunOptions.Timeout"/> (or <see cref="NetTillerStepOptions.StepTimeout"/>), the rule that stops waiting for a body that
/// ignores its token once the deadline and the time that Core needs to close a connection have passed, the mapping of every exception to a <c>[NT:Code]</c> reason that holds no device output and has no inner exception, the scrubbing of the secrets of
/// the credential domain, the token that says whether the device may have been changed, and the host's policy on a connection override for the target that <see cref="ResolveTarget"/> returned.
/// </para>
/// <para>
/// <b>What it does not.</b> It does not stop a body from calling the client with a target that the body built itself, from throwing a failure of its own, from returning text that it did not scrub (<see cref="Scrub"/>,
/// <see cref="BoundOutput"/>), or from registering through the engine's own methods. The engine's per-attempt timeout applies only when the calling workflow sets one, so the deadline of the run is the bound that NetTiller puts on
/// how long a step runs.
/// </para>
/// </remarks>
/// <seealso cref="DeviceStepContext"/>
/// <seealso cref="DeviceStepRunOptions"/>
public sealed class DeviceStepRunner
{
	private const string UNKNOWN_STEP = "The step name is not one that this registration contributed.";

	private const string UNKNOWN_CODE = "The code is not one of the error codes of the steps.";

	private readonly NetTillerStepExecutor _executor;

	private readonly Dictionary<string, string> _operations;

	internal DeviceStepRunner(NetTillerStepExecutor executor, IEnumerable<string> stepNames)
	{
		ArgumentNullException.ThrowIfNull(executor);
		ArgumentNullException.ThrowIfNull(stepNames);

		_executor = executor;
		_operations = stepNames.Distinct(StringComparer.Ordinal).ToDictionary(static name => name, ContributedNames.OperationFor, StringComparer.Ordinal);
	}

	/// <summary>
	/// Resolves the device that a request addresses, applying the host's policy on a connection override.
	/// </summary>
	/// <param name="connection">The connection override of the request, or <see langword="null"/> when the request names none.</param>
	/// <returns>The target without credentials. Its host is the one that the request names when the policy allows it, else the configured one. Its port and device type are set only where the request names a value that differs from the configured one; they are <see langword="null"/> otherwise, so the configured values apply.</returns>
	/// <exception cref="StepFailureException">The policy refuses the override (the failure code is <c>Unsupported</c>), or no host can be resolved.</exception>
	/// <remarks>
	/// The policy is <see cref="NetTillerStepOptions.AllowRequestConnectionOverride"/> of the credential domain. Until the host binds the options of the domain the default applies, which refuses an override (a request can then reach only the configured target).
	/// </remarks>
	public DeviceTarget ResolveTarget(DeviceConnectionOverrideV2? connection) => _executor.ResolveTarget(connection);

	/// <summary>
	/// Runs the body of a step under the deadline, with failure mapping, scrubbing, telemetry and tracing.
	/// </summary>
	/// <typeparam name="T">The result of the step.</typeparam>
	/// <param name="stepName">The name of the step as its <c>[Step]</c> attribute declares it, without the service key; one of the names that the registration contributed.</param>
	/// <param name="target">The device that the step addresses, as <see cref="ResolveTarget"/> returned it; its host and port are named in the failure log.</param>
	/// <param name="body">The work. It receives a token that is cancelled when the deadline elapses or the engine cancels <paramref name="cancellationToken"/>; a body that observes it ends at once.</param>
	/// <param name="options">What the step does to the device; see <see cref="DeviceStepRunOptions"/>.</param>
	/// <param name="cancellationToken">The token that the engine passed to the step: cancelled on a lost lease or a worker shutdown, never as a deadline of the attempt.</param>
	/// <returns>The result of <paramref name="body"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="stepName"/>, <paramref name="target"/>, <paramref name="body"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="stepName"/> is not one of the names that the registration contributed; the text of the exception does not repeat it.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><see cref="DeviceStepRunOptions.Timeout"/> of <paramref name="options"/> is not positive or is longer than 24 hours.</exception>
	/// <exception cref="StepFailureException">
	/// The body failed or the deadline elapsed. The reason is <c>[NT:Code] message</c> with a scrubbed and bounded message, and the failure has no inner exception: the code is <c>Timeout</c> when the deadline elapsed (<c>CommitOutcomeUnknown</c> when
	/// <see cref="DeviceStepRunOptions.CommitRequested"/> is set), or the code that the failure mapper gives the exception. A <see cref="StepFailureException"/> that the body throws itself passes through unchanged.
	/// </exception>
	/// <exception cref="OperationCanceledException">The engine, and not the deadline, stopped the step by cancelling <paramref name="cancellationToken"/>: the exception carries that token and is not a failure of the step, so the engine delivers the work again.</exception>
	/// <remarks>
	/// <para>
	/// When the step changes the device, a failure carries the token that says the device may not be in the state it was in before, unless the failure says that it left the device untouched.
	/// </para>
	/// <para>
	/// A body that turns its own cancellation into a <see cref="StepFailureException"/> while <paramref name="cancellationToken"/> is cancelled is reported as that failure, and not as an <see cref="OperationCanceledException"/>: a failure that the body raises passes through unchanged, and the built-in steps behave the same way.
	/// </para>
	/// </remarks>
	public Task<T> RunAsync<T>(string stepName, DeviceTarget target, Func<CancellationToken, Task<T>> body, DeviceStepRunOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(stepName);
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(body);
		ArgumentNullException.ThrowIfNull(options);

		string operation = OperationOf(stepName);
		if (options.Timeout is { } timeout && (timeout <= TimeSpan.Zero || timeout > NetTillerStepOptionsValidator.MaxStepTimeout))
		{
			throw new ArgumentOutOfRangeException(nameof(options), "The timeout of a run must be greater than zero and at most 24 hours.");
		}

		bool changesDevice = options.ChangesDevice;
		return _executor.RunAsync(
			operation,
			_executor.ResolveDeviceType(target),
			body,
			cancellationToken,
			timeout: options.Timeout,
			commitRequested: options.CommitRequested,
			target: target,
			rollbackFor: info => changesDevice && info.Impact != DeviceStateImpact.None ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded);
	}

	/// <summary>
	/// Creates the failure that a step raises for a problem that it found itself, and reports it in the failure log like a failure of <see cref="RunAsync"/>.
	/// </summary>
	/// <param name="stepName">The name of the step as its <c>[Step]</c> attribute declares it, without the service key; one of the names that the registration contributed.</param>
	/// <param name="target">The device that the step addresses, or <see langword="null"/> when there is none; its host and port are named in the failure log.</param>
	/// <param name="code">The error code, one of <see cref="DeviceErrorCodes"/>: the set is closed, because a reader of a failure accepts only the codes that it knows.</param>
	/// <param name="message">The message. It is scrubbed and bounded, and a <c>[NT:</c> in it is rewritten so that it cannot pass for a token.</param>
	/// <param name="deviceMayHaveChanged">
	/// <see langword="true"/> when the device may not be in the state it was in before the step ran: the reason then carries the token that says so. Required, with no default, because a reason without the token reads as
	/// a failure that left the device alone.
	/// </param>
	/// <param name="cause">The exception that led to the failure, or <see langword="null"/>. Only the name of its type is kept; it is never attached to the failure.</param>
	/// <returns>A <see cref="StepFailureException"/> with a <c>[NT:Code] message</c> reason and no inner exception.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="stepName"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="stepName"/> is not one of the names that the registration contributed, or <paramref name="code"/> is not a known error code; the text of the exception does not repeat either.</exception>
	public StepFailureException CreateFailure(string stepName, DeviceTarget? target, string code, string? message, bool deviceMayHaveChanged, Exception? cause = null)
	{
		ArgumentNullException.ThrowIfNull(stepName);

		string operation = OperationOf(stepName);
		if (!DeviceErrorCodes.IsKnown(code))
		{
			throw new ArgumentException(UNKNOWN_CODE, nameof(code));
		}

		return _executor.CreateLoggedFailure(
			operation,
			target is null ? null : _executor.ResolveDeviceType(target),
			target,
			code,
			message,
			cause,
			deviceMayHaveChanged ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded);
	}

	/// <summary>
	/// Removes the secrets of the credential domain from a text.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns>The text without the configured secrets, among them those of the secrets contributors of the domain; <see langword="null"/> when <paramref name="text"/> is <see langword="null"/>.</returns>
	/// <remarks>Text that a step returns or logs, and that came from a device, goes through this method (or <see cref="BoundOutput"/>) first.</remarks>
	[return: NotNullIfNotNull(nameof(text))]
	public string? Scrub(string? text) => _executor.Scrub(text);

	/// <summary>
	/// Scrubs and bounds a message so that it is safe to put in a failure, a result or a log.
	/// </summary>
	/// <param name="message">The message, or <see langword="null"/>.</param>
	/// <returns>A single line of printable text of at most 1,024 characters, without the secrets of the domain; a <c>[NT:</c> in the message is rewritten to <c>[NT.</c>.</returns>
	public string SafeMessage(string? message) => _executor.SafeMessage(message);

	/// <summary>
	/// Scrubs a text that a step returns and cuts it to the largest length that <see cref="NetTillerStepOptions.MaxOutputLength"/> allows.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns>The scrubbed text, cut when it is longer than the limit without splitting a surrogate pair, and whether it was cut; <see langword="null"/> and <see langword="false"/> for a <see langword="null"/> text.</returns>
	public (string? Text, bool Truncated) BoundOutput(string? text)
	{
		(string? value, bool truncated) = NetTillerOutputPolicy.Cap(_executor.Scrub(text), _executor.Options.MaxOutputLength);
		return (value, truncated);
	}

	private string OperationOf(string stepName)
		=> _operations.TryGetValue(stepName, out string? operation) ? operation : throw new ArgumentException(UNKNOWN_STEP, nameof(stepName));
}
