// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The settings of the repeat of a failed connect: how often the connect step of a call is tried and how long the call waits in between.
/// </summary>
/// <remarks>
/// <para>
/// The options belong to a credential domain: they are the named options whose name is the service key of the builder (the options without a name for the default builder), and
/// <see cref="ConnectRetryBuilderExtensions.UseConnectRetryPolicy(INetTillerBuilder, Action{ConnectRetryOptions}?, bool)"/> and <see cref="ConnectRetryBuilderExtensions.UpdateConnectRetry"/> set them. A host can also bind them from configuration
/// with <c>services.Configure&lt;ConnectRetryOptions&gt;(name, section)</c>. The options are read once, when the client of the domain is first resolved; an invalid value fails the validation of the options at that point (at application start when the verb is asked to validate on start), with a message
/// that names the option and never its value.
/// </para>
/// <para>
/// <b>What is repeated.</b> Only the connect step of a call: opening the connection and preparing the session. Never a command, never a configuration line, never a file transfer, because none of them is safe to repeat blindly.
/// Only a failure that the failure data of the exception calls transient is repeated: a <see cref="NetTillerException"/> whose <see cref="NetTillerException.IsRetriable"/> is <see langword="true"/> and whose
/// <see cref="NetTillerException.FailureKind"/> is <see cref="NetTillerFailureKind.ConnectFailed"/> or <see cref="NetTillerFailureKind.ConnectTimeout"/>. A rejected login, a rejected host key, an unsupported request, a prompt that was
/// not found and a read that timed out are never repeated: the first repeats a login that can lock the account, the others do not change by waiting. A cancellation is never repeated.
/// </para>
/// <para>
/// <b>When.</b> After a failed attempt the call waits, doubling the wait from <see cref="InitialDelay"/> up to <see cref="MaxDelay"/>, and shortens each wait by a random share of up to <see cref="JitterPercent"/> so that many callers
/// that failed together do not return together. The wait is measured on the <see cref="TimeProvider"/> of the client and ends at once when the call is cancelled. The device slot stays held during the waits, so a repeat never queues
/// behind other callers. The worst case of a call is <see cref="MaxAttempts"/> times the connection timeout plus the waits.
/// </para>
/// <para>
/// Every repeat is an event of the connect span, is counted by the <c>nettiller.session.connect.retries</c> instrument and is logged at Debug.
/// </para>
/// </remarks>
public sealed class ConnectRetryOptions
{
	/// <summary>The most attempts <see cref="MaxAttempts"/> can be: the connect span of a call keeps at most eight events, one per repeat and one for the failure of the call.</summary>
	internal const int MAX_ATTEMPTS_LIMIT = 8;

	/// <summary>Gets or sets the most times the connect step of a call is tried, the first try included.</summary>
	/// <value>From 1 to 8. The default is 1: a failed connect is not repeated, so set it above 1 to make the policy repeat.</value>
	public int MaxAttempts { get; set; } = 1;

	/// <summary>Gets or sets the wait after the first failed connect attempt.</summary>
	/// <value>Zero or a positive time of at most <see cref="MaxDelay"/>. The default is 500 milliseconds. The wait doubles for each further attempt. It has no effect while <see cref="MaxAttempts"/> is 1.</value>
	public TimeSpan InitialDelay { get; set; } = TimeSpan.FromMilliseconds(500);

	/// <summary>Gets or sets the longest wait between two connect attempts, before the jitter shortens it.</summary>
	/// <value>A time of at least <see cref="InitialDelay"/> and at most five minutes. The default is ten seconds.</value>
	public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(10);

	/// <summary>Gets or sets the largest share, in percent, of a wait between two connect attempts that is cut off at random.</summary>
	/// <value>From 0 (every wait is the full wait) to 100 (a wait can be cut to nothing). The default is 50: a wait lasts between half of the delay and the whole of it.</value>
	public int JitterPercent { get; set; } = 50;
}
