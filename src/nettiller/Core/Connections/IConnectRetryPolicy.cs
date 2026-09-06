// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Decides whether the connect step of a call is repeated after a failure, how often, and how long it waits in between.
/// </summary>
/// <remarks>
/// <para>
/// The client keeps the loop: it opens the session, and when the attempt fails it asks the policy whether the failure is transient and how long to wait, until <see cref="MaxAttempts"/> attempts have been made, a failure
/// is not transient, or the caller cancels. A policy therefore only answers questions and holds no state about a call, so one instance serves every call of its credential domain from several threads at once; its
/// members must be safe for that and must not throw (the client does guard the observer hook
/// <see cref="CreateObserver"/> and the observer it returns, because they only record). NetTiller.Core ships one policy
/// only, which allows one attempt: a plain <c>AddNetTiller</c> client makes a plain call and never repeats a connect. A
/// package or a host
/// that wants a failed connect repeated registers a policy for the credential domain (the <c>NetTiller.Resilience</c> package has one, with the options of the repeat), through its own verb or directly in the container.
/// </para>
/// <para>
/// With <see cref="MaxAttempts"/> of one the client makes a plain call: the policy is not asked anything, and no observer is created.
/// </para>
/// </remarks>
public interface IConnectRetryPolicy
{
	/// <summary>Gets the most attempts the connect step makes.</summary>
	/// <value>At least 1; 1 means a failed connect is not repeated.</value>
	int MaxAttempts { get; }

	/// <summary>Gets whether a failure is one that the connect step repeats.</summary>
	/// <param name="exception">The failure of the attempt.</param>
	/// <returns><see langword="true"/> when another attempt can succeed; <see langword="false"/> for a failure that a repetition cannot help or must not repeat, for example rejected credentials.</returns>
	bool IsTransient(Exception exception);

	/// <summary>Gets how long to wait after a failed attempt.</summary>
	/// <param name="attempt">The number of the attempt that failed, from 1.</param>
	/// <param name="failure">The failure of that attempt, which a policy may use to wait longer for some failures than for others.</param>
	/// <returns>The time to wait before the next attempt; zero or more.</returns>
	TimeSpan DelayAfter(int attempt, Exception failure);

	/// <summary>Creates the observer that is told about each repeat of the connect step of one call.</summary>
	/// <param name="telemetry">The telemetry of the client, which owns the instruments of the engine: the observer counts the repeat there, so the retry counter and the health counters stay on the one meter of NetTiller.</param>
	/// <param name="deviceType">The device type of the call, as the registry knows it; an observer bounds it before it makes it a tag or a log argument (<see cref="NetTillerTelemetry.BoundDeviceType"/>).</param>
	/// <param name="span">The connect span of the call, or <see langword="null"/> when the call has none of its own.</param>
	/// <param name="logger">The logger of the client, or <see langword="null"/> when it has none.</param>
	/// <returns>The observer, or <see langword="null"/> when the policy records nothing about a repeat. The default is <see langword="null"/>: a policy that is not the one of a telemetry-aware package emits no retry metric, span event or log.</returns>
	/// <remarks>
	/// The client calls this once for each call whose <see cref="MaxAttempts"/> is above one, before the first attempt, and never for a policy that allows one attempt. The observer is then told about each repeat from the
	/// loop of the client (<see cref="IConnectRetryObserver.Retrying"/>). The hook is for telemetry and the client guards it: an exception that it throws is swallowed and the call goes on as if the policy had
	/// returned <see langword="null"/>, so a hook never fails a connect or replaces its failure. The one exception is a cancellation thrown while the token of the call is cancelled, which is the cancellation of the caller and ends the call;
	/// a cancellation or a timeout of the hook itself while the token is not cancelled is swallowed like any other failure.
	/// </remarks>
	IConnectRetryObserver? CreateObserver(NetTillerTelemetry telemetry, string deviceType, Activity? span, ILogger? logger) => null;
}

/// <summary>
/// The policy of a credential domain that no package or host gave another one: one attempt, so a failed connect is not repeated.
/// </summary>
/// <remarks>The client does not ask a policy of one attempt anything, so the answers below are never used by the loop; they say the same thing for a caller that does ask.</remarks>
internal sealed class SingleAttemptConnectRetryPolicy : IConnectRetryPolicy
{
	/// <summary>Gets the one instance: the policy keeps no state.</summary>
	/// <value>The shared instance.</value>
	internal static SingleAttemptConnectRetryPolicy Instance { get; } = new();

	/// <inheritdoc/>
	public int MaxAttempts => 1;

	/// <inheritdoc/>
	public bool IsTransient(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		return false;
	}

	/// <inheritdoc/>
	public TimeSpan DelayAfter(int attempt, Exception failure)
	{
		ArgumentNullException.ThrowIfNull(failure);

		return TimeSpan.Zero;
	}
}
