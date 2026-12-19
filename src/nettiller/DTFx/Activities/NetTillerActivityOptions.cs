// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Configures the DTFx-specific behavior of the NetTiller activities: the overall activity timeout, the sizes of the
/// results persisted in the orchestration history, and whether a request may redirect the connection target.
/// </summary>
/// <remarks>
/// <para>
/// Connection, credential, timeout, host-key, concurrency, jump-host, and redaction settings are not defined here: they
/// belong to <see cref="NetTillerOptions"/>. Both option types are bound under the <b>same name</b>: the default
/// (unkeyed) registration uses the unnamed instance, and a keyed registration uses the instance whose name equals the
/// service key.
/// </para>
/// <para>
/// The DTFx worker never cancels an activity, so <see cref="ActivityTimeout"/> is the only protection against a hung
/// device call. It should be at least as long as the connection and read timeouts in <see cref="NetTillerOptions"/>, and, for
/// activities that commit, longer than the commit timeout (<c>CommitTimeout</c> on the request; 120 seconds by default): when the activity
/// timeout elapses first, a commit-only call, or a push that had written every line, fails as <c>CommitOutcomeUnknown</c>, not <c>Timeout</c>. A push that
/// is cut off in the guard's check, before the session opens, or before its last line was written is a plain <c>Timeout</c>: the commit follows the last line, so
/// nothing was committed.
/// </para>
/// <para>
/// File transfers are the exception: the upload and download activities are never cut off before the Core allowances they depend on
/// (<see cref="NetTillerOptions.SessionAcquireTimeout"/>, <see cref="NetTillerOptions.ConnectionTimeout"/>, and
/// <see cref="NetTillerOptions.FileTransferTimeout"/>, 30 minutes by default) have elapsed, and not before a transfer that hit its timeout can report it
/// (<see cref="NetTillerOptions.SessionCloseTimeout"/> for the bounded close of its connection, plus <see cref="NetTillerOptions.FileTransferCleanupTimeout"/> for the cleanup of a partial file), so their
/// overall timeout is the greater of <see cref="ActivityTimeout"/> and that sum. Lower <see cref="NetTillerOptions.FileTransferTimeout"/> to bound transfers more tightly.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// services.AddOptions&lt;NetTillerOptions&gt;("prod-core").Configure(o =&gt; { o.Username = "automation"; /* ... */ });
/// services.AddOptions&lt;NetTillerActivityOptions&gt;("prod-core").Configure(o =&gt; o.ActivityTimeout = TimeSpan.FromMinutes(10));
/// builder.AddNetTillerActivities("prod-core");
/// </code>
/// </example>
/// <seealso cref="NetTillerOptions"/>
/// <seealso cref="NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions"/>
public sealed class NetTillerActivityOptions
{
	/// <summary>
	/// Gets or sets the maximum wall-clock time a single activity invocation may run, including connecting.
	/// </summary>
	/// <value>A positive <see cref="TimeSpan"/> of at most 24 hours. Defaults to 5 minutes.</value>
	/// <remarks>
	/// When the limit is reached the activity fails with the <c>Timeout</c> error code, or with <c>CommitOutcomeUnknown</c> when the
	/// operation requested a commit that may already have been sent (a commit-only call, or a push that had written every line; a push cut off
	/// before its last line cannot have committed and is a <c>Timeout</c>). A command activity whose commands are not declared as reading fails with <c>TimeoutAfterChange</c> instead, which is not retried
	/// (<see cref="DeviceCommandRequestV2.Intent"/>). The file upload and download activities use a longer limit
	/// when the Core file transfer and connection timeouts need one; see the type remarks. Keep it above <see cref="NetTillerOptions.SessionAcquireTimeout"/> plus <see cref="NetTillerOptions.ConnectionTimeout"/> (30 seconds each by default), so a device that is slow to reach
	/// stays the library's retriable timeout.
	/// </remarks>
	public TimeSpan ActivityTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>
	/// Gets or sets the maximum length, in characters, of the command and configuration output returned in a result.
	/// </summary>
	/// <value>An integer from 1 to 4,194,304. Defaults to 65,536.</value>
	/// <remarks>Longer output is truncated and the result's truncation flag is set.</remarks>
	public int MaxOutputLength { get; set; } = 65_536;

	/// <summary>
	/// Gets or sets the maximum cumulative length, in characters, of the command output returned by one command-batch activity.
	/// </summary>
	/// <value>An integer from 1 to 16,777,216. Defaults to 262,144 (four outputs of the default <see cref="MaxOutputLength"/>).</value>
	/// <remarks>
	/// <para>
	/// The output of every command is still limited by <see cref="MaxOutputLength"/>; this limit bounds their sum, so a batch of
	/// <see cref="MaxCommandsPerRequest"/> large outputs cannot outgrow the orchestration history. It is independent of
	/// <see cref="MaxOutputLength"/> (there is no ordering rule between the two): each returned output is cut to whatever is left of the budget.
	/// The output that crosses the limit is cut off at it, and the output of every later command is dropped (an empty output);
	/// both carry <c>OutputTruncated</c> set to <see langword="true"/>. Outputs the request suppressed do not count and are not marked.
	/// </para>
	/// <para>
	/// Only the returned text is limited. Every command still runs, and its status, error code, and parsed records are returned, and the error
	/// pattern and the output parser see the full output. A single-command activity is limited by <see cref="MaxOutputLength"/> alone.
	/// </para>
	/// </remarks>
	public int MaxBatchOutputLength { get; set; } = 262_144;

	/// <summary>
	/// Gets or sets the maximum number of parsed records returned by one command activity invocation.
	/// </summary>
	/// <value>An integer from 1 to 1,000,000. Defaults to 10,000.</value>
	/// <remarks>
	/// <para>
	/// The output caps bound only the raw text, and the parser reads the full output, so a command with a large table (a routing table, a
	/// MAC address table) could return more records than the orchestration history can hold, especially with <c>ReturnParsedOnly</c>, which drops the
	/// text. Records past the limit are dropped (a record is kept whole or not at all) and the result carries <c>ParsedTruncated</c> set to
	/// <see langword="true"/>. Every command of a batch shares the limit, like <see cref="MaxBatchOutputLength"/>. See also <see cref="MaxParsedLength"/>.
	/// </para>
	/// </remarks>
	public int MaxParsedRecords { get; set; } = 10_000;

	/// <summary>
	/// Gets or sets the maximum estimated size, in characters, of the parsed records returned by one command activity invocation.
	/// </summary>
	/// <value>An integer from 1 to 16,777,216. Defaults to 1,048,576 (1 MiB).</value>
	/// <remarks>
	/// The size of a record is the number of characters in its keys and values plus a small fixed allowance per entry for the serialized
	/// form. The limit is applied together with <see cref="MaxParsedRecords"/> and shared by the commands of a batch; the first record
	/// that does not fit ends the records of the invocation and sets <c>ParsedTruncated</c>. A single record larger than the limit
	/// yields no records at all.
	/// </remarks>
	public int MaxParsedLength { get; set; } = 1_048_576;

	/// <summary>
	/// Gets or sets the maximum length, in characters, of the redacted configuration text returned in a snapshot.
	/// </summary>
	/// <value>An integer from 1 to 4,194,304. Defaults to 1,048,576 (1 MiB).</value>
	/// <remarks>The snapshot hash always covers the full configuration; only the returned text is truncated.</remarks>
	public int MaxConfigLength { get; set; } = 1_048_576;

	/// <summary>
	/// Gets or sets the key of the keyed hash (HMAC-SHA256) that a configuration read returns when its request asks for it (<c>DeviceGetConfigRequestV2.KeyedHash</c>).
	/// </summary>
	/// <value>
	/// The key as base64 text of at least <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> bytes (32 random bytes are a good key), or <see langword="null"/> (the default) for none, in which case a request that asks
	/// for the keyed hash fails with the <c>Unsupported</c> code before the device is contacted.
	/// </value>
	/// <remarks>
	/// <para>
	/// The key belongs to the worker and never travels: a request carries only the flag, because a request is written to the history of the orchestration, which would store the key in clear text. Read the
	/// value from a secret store of the host (user secrets, an environment variable, a vault), never from a file in the repository. The worker removes the text of the key from every text it returns, like the
	/// credentials of the credential domain, and no message of a failure quotes it.
	/// </para>
	/// <para>
	/// Hashes made with different keys, or one with a key and one without, are not comparable: change the key only together with the previous hashes of the backups.
	/// </para>
	/// </remarks>
	public string? ConfigHashKey { get; set; }

	/// <summary>
	/// Gets or sets the maximum decoded size, in bytes, of an inline (base64) upload.
	/// </summary>
	/// <value>An integer from 0 to 1,048,576. Zero disables inline uploads. Defaults to 65,536.</value>
	public int MaxInlineTransferBytes { get; set; } = 65_536;

	/// <summary>
	/// Gets or sets the maximum number of commands accepted in one batch, configuration, or rollback request.
	/// </summary>
	/// <value>An integer from 1 to 10,000. Defaults to 500.</value>
	public int MaxCommandsPerRequest { get; set; } = 500;

	/// <summary>
	/// Gets or sets whether a request may override the host, port, or device type of the connection target.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to honor <c>DeviceConnectionOverrideV2</c> values; <see langword="false"/> to fail requests
	/// that name a host, port, or device type other than the configured one with the <c>Unsupported</c> error code. Defaults to <see langword="false"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// With the default (<see langword="false"/>) a request can reach only the configured target. Enabling it lets a request redirect
	/// the configured credentials to any host and port: an override never carries credentials, so it cannot change the account a
	/// session authenticates as, but the session presents the credentials of the domain to whatever target the request names.
	/// </para>
	/// <para>
	/// A value that equals the configuration is not an override: the host and device type (compared without regard to case) and the port
	/// (<see cref="NetTillerOptions.Port"/>, unset by default: a request naming any explicit port then always counts as an override, since
	/// there is nothing configured for it to repeat) of a request may repeat what <see cref="NetTillerOptions"/> already configures.
	/// Orchestrations always send the host, port, and device type of their target, so a domain that configures its single device
	/// (<see cref="NetTillerOptions.Host"/>) can disable overrides and still run them. A domain without a configured host cannot: its
	/// requests must name one, which disabled overrides forbid, and the failure says so.
	/// </para>
	/// </remarks>
	public bool AllowRequestConnectionOverride { get; set; }
}
