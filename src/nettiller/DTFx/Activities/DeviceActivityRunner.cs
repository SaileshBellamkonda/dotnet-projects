// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Runs the activities that a package contributes the way NetTiller runs its own: under a deadline, with failures mapped to <c>[NT:Code]</c> reasons, secrets scrubbed, and the activity metered and traced.
/// </summary>
/// <remarks>
/// <para>
/// A runner belongs to one registration (see <see cref="ContributedActivitiesDurableTaskWorkerBuilderExtensions.AddContributedActivities"/>) and to one resolution of its activities: it holds the options and the secrets that were read when the
/// activities were resolved, so a package must not keep it beyond the activity instance it was given to. It only runs the activities that the registration contributed, each under the operation that the name of the activity derives
/// (<c>Sample/Echo</c> is metered as <c>sample.echo</c>, in the instruments <c>activity.nettiller.sample.echo.*</c>).
/// </para>
/// <para>
/// <b>What it guarantees.</b> For work that is run through <see cref="RunAsync"/>: the deadline of <see cref="DeviceActivityRunOptions.Timeout"/> (or <see cref="NetTillerActivityOptions.ActivityTimeout"/>), the rule that stops waiting for a body that
/// ignores its token once the deadline and the time that Core needs to close a connection have passed, the mapping of every exception to a <c>[NT:Code]</c> reason that holds no device output and has no inner exception, the scrubbing of the secrets of
/// the credential domain, the token that says whether the device may have been changed, and the host's policy on a connection override for the target that <see cref="ResolveTarget"/> returned.
/// </para>
/// <para>
/// <b>What it does not.</b> It does not stop a body from calling the client with a target that the body built itself, from throwing a failure of its own, from returning text that it did not scrub (<see cref="Scrub"/>,
/// <see cref="BoundOutput"/>), or from registering through the engine's own methods. The Durable Task worker passes an activity no cancellation token and does not cancel a running activity when it stops, so the deadline is the only bound on how
/// long an activity runs, and an activity that outlives the lock of its work item is run again by another dispatcher: an activity must be safe to repeat.
/// </para>
/// </remarks>
/// <seealso cref="DeviceActivityContext"/>
/// <seealso cref="DeviceActivityRunOptions"/>
public sealed class DeviceActivityRunner
{
	private const string UNKNOWN_ACTIVITY = "The activity name is not one that this registration contributed.";

	private const string UNKNOWN_CODE = "The code is not one of the error codes of the activities.";

	private readonly NetTillerActivityExecutor _executor;

	private readonly Dictionary<string, string> _operations;

	internal DeviceActivityRunner(NetTillerActivityExecutor executor, IEnumerable<string> activityNames)
	{
		ArgumentNullException.ThrowIfNull(executor);
		ArgumentNullException.ThrowIfNull(activityNames);

		_executor = executor;
		_operations = activityNames.Distinct(StringComparer.Ordinal).ToDictionary(static name => name, ContributedNames.OperationFor, StringComparer.Ordinal);
	}

	/// <summary>
	/// Resolves the device that a request addresses, applying the host's policy on a connection override.
	/// </summary>
	/// <param name="connection">The connection override of the request, or <see langword="null"/> when the request names none.</param>
	/// <returns>The target without credentials. Its host is the one that the request names when the policy allows it, else the configured one. Its port and device type are set only where the request names a value that differs from the configured one; they are <see langword="null"/> otherwise, so the configured values apply.</returns>
	/// <exception cref="DurableTaskFailureException">The policy refuses the override (the failure code is <c>Unsupported</c>), or no host can be resolved.</exception>
	/// <remarks>
	/// The policy is <see cref="NetTillerActivityOptions.AllowRequestConnectionOverride"/> of the credential domain. Until the host binds the options of the domain the default applies, which refuses an override (a request can then reach only the configured target).
	/// </remarks>
	public DeviceTarget ResolveTarget(DeviceConnectionOverrideV2? connection) => _executor.ResolveTarget(connection);

	/// <summary>
	/// Runs the body of an activity under the deadline, with failure mapping, scrubbing, telemetry and tracing.
	/// </summary>
	/// <typeparam name="T">The result of the activity.</typeparam>
	/// <param name="activityName">The name of the activity as its <c>[Activity]</c> attribute declares it, without the service key; one of the names that the registration contributed.</param>
	/// <param name="target">The device that the activity addresses, as <see cref="ResolveTarget"/> returned it; its host and port are named in the failure log.</param>
	/// <param name="body">The work. It receives a token that is cancelled when the deadline elapses; a body that observes it ends at once.</param>
	/// <param name="options">What the activity does to the device; see <see cref="DeviceActivityRunOptions"/>.</param>
	/// <returns>The result of <paramref name="body"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="activityName"/>, <paramref name="target"/>, <paramref name="body"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="activityName"/> is not one of the names that the registration contributed; the text of the exception does not repeat it.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><see cref="DeviceActivityRunOptions.Timeout"/> of <paramref name="options"/> is not positive or is longer than 24 hours.</exception>
	/// <exception cref="DurableTaskFailureException">
	/// The body failed or the deadline elapsed. The reason is <c>[NT:Code] message</c> with a scrubbed and bounded message, and the failure has no inner exception: the code is <c>Timeout</c> when the deadline elapsed (<c>CommitOutcomeUnknown</c> when
	/// <see cref="DeviceActivityRunOptions.CommitRequested"/> is set), or the code that the failure mapper gives the exception. A <see cref="DurableTaskFailureException"/> that the body throws itself passes through unchanged.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The method has no cancellation token: the Durable Task worker passes none to an activity, so there is none to link to the deadline. When the activity changes the device, a failure carries the token that says the device may not be in
	/// the state it was in before, unless the failure says that it left the device untouched.
	/// </para>
	/// </remarks>
	public Task<T> RunAsync<T>(string activityName, DeviceTarget target, Func<CancellationToken, Task<T>> body, DeviceActivityRunOptions options)
	{
		ArgumentNullException.ThrowIfNull(activityName);
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(body);
		ArgumentNullException.ThrowIfNull(options);

		string operation = OperationOf(activityName);
		if (options.Timeout is { } timeout && (timeout <= TimeSpan.Zero || timeout > NetTillerActivityOptionsValidator.MaxActivityTimeout))
		{
			throw new ArgumentOutOfRangeException(nameof(options), "The timeout of a run must be greater than zero and at most 24 hours.");
		}

		bool changesDevice = options.ChangesDevice;
		return _executor.RunAsync(
			operation,
			_executor.ResolveDeviceType(target),
			body,
			timeout: options.Timeout,
			commitRequested: options.CommitRequested,
			target: target,
			rollbackFor: info => changesDevice && info.Impact != DeviceStateImpact.None ? NetTillerRollbackOutcome.Unknown : NetTillerRollbackOutcome.NotNeeded);
	}

	/// <summary>
	/// Creates the failure that an activity raises for a problem that it found itself, and reports it in the failure log like a failure of <see cref="RunAsync"/>.
	/// </summary>
	/// <param name="activityName">The name of the activity as its <c>[Activity]</c> attribute declares it, without the service key; one of the names that the registration contributed.</param>
	/// <param name="target">The device that the activity addresses, or <see langword="null"/> when there is none; its host and port are named in the failure log.</param>
	/// <param name="code">The error code, one of <see cref="DeviceErrorCodes"/>: the set is closed, because a reader of a failure accepts only the codes that it knows.</param>
	/// <param name="message">The message. It is scrubbed and bounded, and a <c>[NT:</c> in it is rewritten so that it cannot pass for a token.</param>
	/// <param name="deviceMayHaveChanged">
	/// <see langword="true"/> when the device may not be in the state it was in before the activity ran: the reason then carries the token that says so. Required, with no default, because a reason without the token reads as
	/// a failure that left the device alone.
	/// </param>
	/// <param name="cause">The exception that led to the failure, or <see langword="null"/>. Only the name of its type is kept; it is never attached to the failure.</param>
	/// <returns>A <see cref="DurableTaskFailureException"/> with a <c>[NT:Code] message</c> reason and no inner exception.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="activityName"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="activityName"/> is not one of the names that the registration contributed, or <paramref name="code"/> is not a known error code; the text of the exception does not repeat either.</exception>
	public DurableTaskFailureException CreateFailure(string activityName, DeviceTarget? target, string code, string? message, bool deviceMayHaveChanged, Exception? cause = null)
	{
		ArgumentNullException.ThrowIfNull(activityName);

		string operation = OperationOf(activityName);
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
	/// <remarks>Text that an activity returns or logs, and that came from a device, goes through this method (or <see cref="BoundOutput"/>) first.</remarks>
	[return: NotNullIfNotNull(nameof(text))]
	public string? Scrub(string? text) => _executor.Scrub(text);

	/// <summary>
	/// Scrubs and bounds a message so that it is safe to put in a failure, a result or a log.
	/// </summary>
	/// <param name="message">The message, or <see langword="null"/>.</param>
	/// <returns>A single line of printable text of at most 1,024 characters, without the secrets of the domain; a <c>[NT:</c> in the message is rewritten to <c>[NT.</c>.</returns>
	public string SafeMessage(string? message) => _executor.SafeMessage(message);

	/// <summary>
	/// Scrubs a text that an activity returns and cuts it to the largest length that <see cref="NetTillerActivityOptions.MaxOutputLength"/> allows.
	/// </summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns>The scrubbed text, cut when it is longer than the limit without splitting a surrogate pair, and whether it was cut; <see langword="null"/> and <see langword="false"/> for a <see langword="null"/> text.</returns>
	public (string? Text, bool Truncated) BoundOutput(string? text)
	{
		(string? value, bool truncated) = NetTillerOutputPolicy.Cap(_executor.Scrub(text), _executor.Options.MaxOutputLength);
		return (value, truncated);
	}

	private string OperationOf(string activityName)
		=> _operations.TryGetValue(activityName, out string? operation) ? operation : throw new ArgumentException(UNKNOWN_ACTIVITY, nameof(activityName));
}
