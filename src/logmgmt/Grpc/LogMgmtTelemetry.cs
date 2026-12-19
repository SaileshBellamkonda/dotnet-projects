// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.LogMgmt;

/// <summary>
/// The telemetry of the log service: the names of its meter and activity source, and of what it records on them.
/// </summary>
/// <remarks>
/// <para>
/// A host subscribes with <c>AddMeter(LogMgmtTelemetry.METER_NAME)</c> and
/// <c>AddSource(LogMgmtTelemetry.ACTIVITY_SOURCE_NAME)</c>. The application id of an entry is chosen by the caller, so it is
/// never a tag.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class LogMgmtTelemetry
{
	/// <summary>The name of the meter.</summary>
	public const string METER_NAME = "GoldBull.LogMgmt";

	/// <summary>The name of the activity source.</summary>
	public const string ACTIVITY_SOURCE_NAME = "GoldBull.LogMgmt";

	/// <summary>The version of the meter and of the activity source.</summary>
	public const string VERSION = "V1";

	/// <summary>
	/// The counter of the entries, tagged with <see cref="TAG_OUTCOME"/>: <c>accepted</c> (stored), <c>rejected_invalid</c>
	/// (refused as invalid, or skipped by <c>Stream</c> as dated outside the window) or <c>failed_storage</c> (the store failed).
	/// Entries with the level <c>None</c> are not counted.
	/// </summary>
	public const string INGEST_ENTRIES = "logmgmt.ingest.entries";

	/// <summary>The counter of the calls, tagged with <see cref="TAG_RPC"/>.</summary>
	public const string INGEST_REQUESTS = "logmgmt.ingest.requests";

	/// <summary>The histogram of the duration of a call in milliseconds, tagged with <see cref="TAG_RPC"/>.</summary>
	public const string INGEST_DURATION = "logmgmt.ingest.duration";

	/// <summary>The tag of the outcome of an entry.</summary>
	public const string TAG_OUTCOME = "logmgmt.outcome";

	/// <summary>The tag of the call: <c>write</c> or <c>stream</c>.</summary>
	public const string TAG_RPC = "logmgmt.rpc";

	// Not disposed: they live as long as the process.
	private static readonly Meter _meter = new(METER_NAME, VERSION);
	private static readonly Counter<long> _entries = _meter.CreateCounter<long>(INGEST_ENTRIES, description: "Log entries by outcome.");
	private static readonly Counter<long> _requests = _meter.CreateCounter<long>(INGEST_REQUESTS, description: "Calls of the log service.");
	private static readonly Histogram<double> _duration = _meter.CreateHistogram<double>(INGEST_DURATION, "ms", "Duration of a call of the log service.");

	internal static ActivitySource Source { get; } = new(ACTIVITY_SOURCE_NAME, VERSION);

	internal static void Accepted(int count) => Count(count, "accepted");

	internal static void Rejected(int count) => Count(count, "rejected_invalid");

	internal static void FailedStorage(int count) => Count(count, "failed_storage");

	internal static void Request(string rpc, TimeSpan elapsed)
	{
		KeyValuePair<string, object?> tag = new(TAG_RPC, rpc);
		_requests.Add(1, tag);
		_duration.Record(elapsed.TotalMilliseconds, tag);
	}

	private static void Count(int count, string outcome) => _entries.Add(count, new KeyValuePair<string, object?>(TAG_OUTCOME, outcome));
}
