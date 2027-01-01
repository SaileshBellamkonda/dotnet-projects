// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Who owns a block of event ids.
/// </summary>
internal enum LogEventOwner
{
	/// <summary>The block belongs to this assembly (<c>NetTiller.Core</c>).</summary>
	Core = 0,

	/// <summary>The block belongs to a plugin package; this assembly must not use it.</summary>
	Plugin = 1,
}

/// <summary>
/// One block of event ids: the shared <see cref="LogEventRange"/> plus who owns it and what holds its events.
/// </summary>
/// <param name="Area">What the block is for.</param>
/// <param name="First">The first id of the block.</param>
/// <param name="Last">The last id of the block.</param>
/// <param name="Owner">Who may use the block.</param>
/// <param name="Holder">The type or package that holds the events of the block, or what it is reserved for.</param>
internal sealed record NetTillerLogEventRange(string Area, int First, int Last, LogEventOwner Owner, string Holder) : LogEventRange(Area, First, Last);

/// <summary>
/// The registry of the event ids of every <c>[LoggerMessage]</c> method of NetTiller: the blocks, who owns them, and the ids that exist. A test reads the attributes of the assembly and fails when an id is not inside a block
/// of this assembly, is used twice, or was not set explicitly.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why explicit ids.</b> The generator hashes the method name when no id is given, so an id would change with a rename and a dashboard or an alert rule that filters on it would break silently. Every method therefore sets
/// <c>EventId</c> from a constant of this class and an <c>EventName</c>, and the constants of one area live in one nested class, so the next free id of an area is visible at a glance.
/// </para>
/// <para>
/// <b>The blocks.</b> The thousands follow the telemetry design (1000 connection, 2000 session and I/O, 3000 configuration and commit, 4000 files, 5000 detection and parsing, 6000 leases and pools, 7000 reserved for packages, 8000
/// getters, state and candidates); 9000 holds the telemetry itself, 10000 the feature model and 11000 governance and resilience. The rows that a plugin owns in <see cref="Ranges"/> are set aside for plugin families and this assembly must not use them. The blocks of the packages that
/// come later start at 14000: a new first-party package that has no row of its own in <see cref="Ranges"/> takes a block from 14000 to 18999, the test packages use 19000 to 19999, and a package of a third party takes a block from 20000. A package that carries one of the plugin rows
/// reserves its block inside that row and takes nothing from 14000. A package outside this assembly reserves its block with <see cref="LogEventBlocks.Check(string, LogEventRange)"/> and keeps its ids there, so within a process no two packages share an id: a block that shares an id with a block of
/// this assembly, or with a block that another package reserved in the same process, is refused. The registry is per
/// process; the owners of the packages agree the blocks out of band. The packages that carry a transport keep their
/// blocks inside the rows of the connection thousand that follow the block of this assembly (1100 to 1999); this
/// assembly names none of them.
/// </para>
/// <para>
/// <b>Rules for a message.</b> The template is fixed text with named placeholders; the arguments are bounded values (enumerations, counts, type names, an operation name), never a command, a configuration line, device
/// output, a banner, a prompt or a credential. Nothing at <see cref="LogLevel.Information"/> or above carries a host; the one exception is the Warning of an abandoned close, which names the endpoint because an operator has
/// no other way to find the device whose close hung (the endpoint is configuration, not device text). An exception object is never an argument: a failure is described with the fields of a
/// <see cref="DeviceFailureDiagnostic"/>. Failures that are thrown to the caller are logged once, at Debug, by the operation scope; the caller owns reporting them.
/// </para>
/// </remarks>
internal static class NetTillerLogEvents
{
	/// <summary>The blocks, in order of their first id. The blocks of one owner do not overlap and no two blocks overlap.</summary>
	internal static readonly IReadOnlyList<NetTillerLogEventRange> Ranges =
	[
		new("Connection (client level: close, probe)", 1000, 1099, LogEventOwner.Core, "NetTillerLog.Connection.cs"),
		new("Connection (reserved for packages, 1100 to 1199)", 1100, 1199, LogEventOwner.Plugin, "reserved for packages"),
		new("Connection (reserved for packages, 1200 to 1299)", 1200, 1299, LogEventOwner.Plugin, "reserved for packages"),
		new("Connection (reserved for packages, 1300 to 1999)", 1300, 1999, LogEventOwner.Plugin, "reserved for packages"),
		new("Session and I/O (read engine, state machine, drivers, pre-flight)", 2000, 2999, LogEventOwner.Core, "NetTillerLog.Session.cs (2000 to 2006); the rest is reserved for future use"),
		new("Configuration and commit", 3000, 3999, LogEventOwner.Core, "NetTillerLog.Session.cs (3000 to 3003); the rest is reserved for future use"),
		new("Files", 4000, 4999, LogEventOwner.Core, "reserved for future use"),
		new("Detection and parsing", 5000, 5999, LogEventOwner.Core, "reserved for future use"),
		new("Leases and pools", 6000, 6999, LogEventOwner.Core, "NetTillerLog.Pool.cs (6000 to 6002), NetTillerLog.Lease.cs (6100 to 6104); the rest is reserved for future use"),
		new("Reserved for packages (7000 to 7999)", 7000, 7999, LogEventOwner.Plugin, "reserved for packages"),
		new("Getters, state and candidates", 8000, 8999, LogEventOwner.Core, "reserved for future use"),
		new("Telemetry: operation lifecycle", 9000, 9099, LogEventOwner.Core, "TelemetryLog.Operation"),
		new("Telemetry: session transcript", 9100, 9199, LogEventOwner.Core, "TelemetryLog.Transcript"),
		new("Telemetry: health", 9200, 9299, LogEventOwner.Core, "reserved for future use"),
		new("Features (feature model and capability providers of a lease)", 10000, 10999, LogEventOwner.Core, "NetTillerLog.Lease.cs (10000 and 10001), FeatureStartupReport (10002); the rest is reserved for future use"),
		new("Governance and resilience", 11000, 11999, LogEventOwner.Core, "AuditOperationFilter (11000), ConnectionGuardChain (11010), AbandonableCalls (11020), NameBasedPayloadRedactor (11030); the rest is reserved for future use"),
		new("Reserved for packages (12000 to 12999)", 12000, 12999, LogEventOwner.Plugin, "reserved for packages"),
		new("Management (compliance, rendering, archive)", 13000, 13999, LogEventOwner.Plugin, "reserved for future plugin families"),
	];

	/// <summary>The event ids of the connection area.</summary>
	/// <remarks>Id 1002 (ConnectRetrying) is retired: the message moved to id 14000 of the NetTiller.Resilience block when the connect retry left NetTiller.Core. Id 1002 stays inside the Core block 1000 to 1099 and is never reused.</remarks>
	internal static class Connection
	{
		/// <summary>Closing the connection of a session did not finish in time and was abandoned.</summary>
		internal const int SESSION_CLOSE_ABANDONED = 1000;

		/// <summary>A connection probe finished.</summary>
		internal const int PROBE_COMPLETED = 1001;
	}

	/// <summary>The event ids of the pool area (6000 to 6999); the lease coordinators continue after the last id here.</summary>
	internal static class Pool
	{
		/// <summary>The session pool closed an idle session on its own.</summary>
		internal const int SESSION_EVICTED = 6000;

		/// <summary>The session pool closed a session that a call gave back instead of keeping it.</summary>
		internal const int SESSION_DISCARDED = 6001;

		/// <summary>A sweep of the session pool failed.</summary>
		internal const int SWEEP_FAILED = 6002;
	}

	/// <summary>The event ids of the session lease and of the coordinator that keeps its leases in a store, in the block of the leases and pools (6000 to 6999); they start at 6100.</summary>
	internal static class Lease
	{
		/// <summary>The lease coordinator lost a lease while a caller held it, and the connection was cut.</summary>
		internal const int LEASE_LOST = 6100;

		/// <summary>The lease store could not be reached when a lease was asked for; the failure policy of the request decided what followed.</summary>
		internal const int LEASE_STORE_UNAVAILABLE = 6101;

		/// <summary>A renewal of a lease failed in the lease store.</summary>
		internal const int LEASE_RENEWAL_FAILED = 6102;

		/// <summary>The release of a lease failed in the lease store, so its slots lapse by their time-to-live.</summary>
		internal const int LEASE_RELEASE_FAILED = 6103;

		/// <summary>An endpoint protocol that is carried on a channel was opened in a credential domain that offers no channel.</summary>
		internal const int ENDPOINT_CHANNEL_UNAVAILABLE = 6104;

		internal const int DEVICE_UNDER_TWO_IDENTITIES = 6105;
	}

	/// <summary>The event ids of the features block (10000 to 10999): the capability providers that packages register, as a lease uses them, and the catalog of the features at the start of the host.</summary>
	internal static class Features
	{
		/// <summary>A capability provider failed while a lease asked it for a facility.</summary>
		internal const int CAPABILITY_PROVIDER_FAILED = 10000;

		/// <summary>A facility failed to dispose, or did not finish within the close bound, when its lease ended.</summary>
		internal const int FACILITY_DISPOSE_FAILED = 10001;

		/// <summary>The host started with the features that the verbs registered; the one line that reports the catalog.</summary>
		internal const int FEATURES_IN_FORCE = 10002;
	}

	/// <summary>The event ids of the session and I/O area (2000 to 2999); the engine continues after the last id here.</summary>
	internal static class Session
	{
		/// <summary>A device session was prepared.</summary>
		internal const int SESSION_PREPARED = 2000;

		/// <summary>A session was poisoned: the state of its shell is not known.</summary>
		internal const int SESSION_POISONED = 2001;

		/// <summary>The driver cleanup was skipped because the shell state is unknown.</summary>
		internal const int CLEANUP_SKIPPED = 2002;

		/// <summary>The driver cleanup failed during disposal and was ignored.</summary>
		internal const int CLEANUP_FAILED = 2003;

		/// <summary>Closing the transport failed during disposal and was ignored.</summary>
		internal const int TRANSPORT_CLOSE_FAILED = 2004;

		/// <summary>A best-effort operation failed and was ignored.</summary>
		internal const int IGNORED_FAILURE = 2005;

		/// <summary>A session was closed while an operation was running and the operation ignored its cancellation.</summary>
		internal const int OPERATION_IGNORED_CLOSE = 2006;
	}

	/// <summary>The event ids of the configuration and commit area (3000 to 3999); the engine continues after the last id here.</summary>
	internal static class Configuration
	{
		/// <summary>The device rejected a configuration command.</summary>
		internal const int CONFIG_ERROR_DETECTED = 3000;

		/// <summary>The candidate configuration already held uncommitted changes, so a send that asked to discard on error was refused.</summary>
		internal const int CANDIDATE_NOT_CLEAN = 3001;

		/// <summary>The candidate configuration was discarded after a failed send.</summary>
		internal const int CANDIDATE_DISCARDED = 3002;

		/// <summary>Discarding the candidate configuration after a rejected line failed.</summary>
		internal const int CANDIDATE_DISCARD_FAILED = 3003;
	}

	/// <summary>The event ids of the operation lifecycle.</summary>
	internal static class Operation
	{
		/// <summary>An operation started.</summary>
		internal const int STARTED = 9000;

		/// <summary>An operation completed.</summary>
		internal const int COMPLETED = 9001;

		/// <summary>An operation failed.</summary>
		internal const int FAILED = 9002;

		/// <summary>A stream ended after it had dropped events.</summary>
		internal const int STREAM_EVENTS_DROPPED = 9003;
	}

	/// <summary>The event ids of the session transcript.</summary>
	internal static class Transcript
	{
		/// <summary>A transcript could not be written and was disabled for its session.</summary>
		internal const int UNAVAILABLE = 9100;

		/// <summary>A transcript reached its size limit.</summary>
		internal const int LIMIT_REACHED = 9101;

		/// <summary>A transcript file was created.</summary>
		internal const int FILE_CREATED = 9102;
	}

	/// <summary>The event ids of the governance area (11000 to 11999); the next free id of the area follows the last one here.</summary>
	internal static class Governance
	{
		/// <summary>An audit sink threw, was canceled or did not answer in time, and its event was dropped.</summary>
		internal const int AUDIT_SINK_FAILED = 11000;

		/// <summary>A connection guard threw, was canceled or did not answer in time when it was told how an attempt to connect ended, and the attempt went on.</summary>
		internal const int CONNECTION_GUARD_OBSERVE_FAILED = 11010;

		/// <summary>A session write gate or a connection guard did not answer within its time bound, and the call it judged was refused.</summary>
		internal const int CALL_TIMED_OUT = 11020;

		/// <summary><c>NameBasedPayloadRedactor</c> withheld a payload that it could not redact.</summary>
		internal const int PAYLOAD_WITHHELD = 11030;
	}
}
