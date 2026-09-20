// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The log-event block of the resilience package (event ids 14000 to 14099).
/// </summary>
/// <remarks>
/// <para>
/// The event ids 14000 to 14099 are the block that this package reserves for itself (<see cref="Block"/>), in the range that NetTiller.Core sets aside for the first-party packages that have no row of their own. The tests of the package
/// ask <see cref="LogEventBlocks.Check(string, LogEventRange)"/> whether the block is free and check every id of the log messages against it; the package never asks at run time. The log messages themselves are declared in the
/// class that writes them (<see cref="ConnectRetryTelemetry"/> for the connect retry, <see cref="TokenBucket.TokenBucketTelemetry"/>, <see cref="CircuitBreaker.CircuitBreakerTelemetry"/> and <see cref="Lockout.LockoutTelemetry"/> for the guards), and use the constants below.
/// </para>
/// <para>
/// The ids are allocated one after the other, in the order of the messages: the connect retry first, then the guards. An id is never reused and never moves; a new message takes the next free id. The messages of the guards are written when a guard changes
/// state or when a table that was not full has no room for a newcomer (once for each such episode), never for each attempt, and none of them names a device, a host, a credential, a command or the text of a failure.
/// </para>
/// </remarks>
internal static class ResilienceLogBlock
{
	/// <summary>The owner of the block: the full name of this assembly, as the owner of every verb of the package is.</summary>
	internal const string OWNER = ConnectRetryBuilderExtensions.OWNER;

	/// <summary>The first id of the block that this package reserves.</summary>
	internal const int FIRST = 14000;

	/// <summary>The last id of the block that this package reserves.</summary>
	internal const int LAST = 14099;

	/// <summary>The id of the message that tells the connect step of a call failed with a transient failure and will be repeated.</summary>
	internal const int CONNECT_RETRYING = 14000;

	/// <summary>The id of the message that tells the table of the token bucket has no room for a device without a bucket, because every bucket in it is in use.</summary>
	internal const int TOKEN_BUCKET_SATURATED = 14001;

	/// <summary>The id of the message that tells a circuit of the circuit breaker opened after repeated connect failures.</summary>
	internal const int CIRCUIT_OPENED = 14002;

	/// <summary>The id of the message that tells a circuit of the circuit breaker closed because a device that had failed to connect answered again.</summary>
	internal const int CIRCUIT_CLOSED = 14003;

	/// <summary>The id of the message that tells the table of the circuit breaker is full and no circuit could be replaced, so a device that failed to connect is not tracked.</summary>
	internal const int CIRCUIT_UNTRACKED = 14004;

	/// <summary>The id of the message that tells a pair of a device and credentials reached the refusal limit of the lockout guard and is locked.</summary>
	internal const int LOCKOUT_LOCKED = 14005;

	/// <summary>The id of the message that tells the table of the lockout guard is full and no entry could be replaced, so a refusal by a device is not counted.</summary>
	internal const int LOCKOUT_UNTRACKED = 14006;

	/// <summary>Gets the block of the package: the area that names it and the ids that it owns.</summary>
	/// <value>The block that the package reserves with <see cref="LogEventBlocks.Check(string, LogEventRange)"/>.</value>
	internal static LogEventRange Block { get; } = new("Resilience (connect retry and guards)", FIRST, LAST);
}
