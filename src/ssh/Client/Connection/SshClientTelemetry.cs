// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// The spans and metrics of the client, under the activity source and the meter <c>GoldBull.Ssh.Client</c>.
/// </summary>
/// <remarks>
/// <para>
/// No tag names a host, a user, a command or a session, and none holds what a peer sent or what an error says. A name
/// that could be anything is reported as one of the known ones or as <c>other</c>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshClientTelemetry
{
	/// <summary>The program of a session channel is a shell.</summary>
	public const string SHELL = "shell";

	/// <summary>The program of a session channel is a command.</summary>
	public const string COMMAND = "exec";

	/// <summary>The session channel carries a subsystem.</summary>
	public const string SUBSYSTEM = "subsystem";

	private const string NAME = "GoldBull.Ssh.Client";
	private const string ERROR_TYPE = "error.type";
	private const string CHANNEL_TYPE = "ssh.channel.type";
	private const string SESSION_REQUEST = "ssh.session.request";

	private static readonly ActivitySource Source = new(NAME);
	private static readonly Meter Instruments = new(NAME);

	private static readonly Histogram<double> ConnectDuration = Instruments.CreateHistogram(
		"ssh.client.connect.duration",
		unit: "s",
		description: "The time from opening the carrier until the user is authenticated.",
		tags: null,
		advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30] });

	private static readonly Histogram<double> AuthenticationDuration = Instruments.CreateHistogram(
		"ssh.client.authentication.duration",
		unit: "s",
		description: "The time from the end of the key exchange until the user is accepted or refused.",
		tags: null,
		advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60] });

	private static readonly UpDownCounter<long> OpenConnections =
		Instruments.CreateUpDownCounter<long>("ssh.client.connections", "{connection}", "The connections that are open.");

	private static readonly Counter<long> Channels =
		Instruments.CreateCounter<long>("ssh.client.channels", "{channel}", "The channels that were asked for.");

	private static readonly Counter<long> Sessions =
		Instruments.CreateCounter<long>("ssh.client.sessions", "{session}", "The programs and subsystems that were asked for.");

	private static readonly Counter<long> Reconnects =
		Instruments.CreateCounter<long>("ssh.client.reconnect.attempts", "{attempt}", "The attempts to make a lost connection again.");

	/// <summary>Starts the span of one connect.</summary>
	/// <param name="overTcp">Whether the built-in TCP connector opens the carrier; another one says nothing of what it uses.</param>
	public static Activity? StartConnect(bool overTcp)
	{
		Activity? span = Source.StartActivity("ssh.connect", ActivityKind.Client)?
			.SetTag("network.protocol.name", "ssh")
			.SetTag("network.protocol.version", "2.0");

		return overTcp ? span?.SetTag("network.transport", "tcp") : span;
	}

	public static Activity? StartAuthentication() => Source.StartActivity("ssh.authenticate", ActivityKind.Client);

	/// <summary>Records how long an authentication took and how it ended.</summary>
	/// <param name="duration">The time it took.</param>
	/// <param name="method">The name of the method that got in, unless it failed.</param>
	/// <param name="failure">What ended it, when it failed.</param>
	public static void RecordAuthentication(TimeSpan duration, string? method, Exception? failure) =>
		AuthenticationDuration.Record(
			duration.TotalSeconds,
			Outcome(method is null ? default : new TagList { { "ssh.auth.method", method } }, failure));

	public static Activity? StartChannel(string channelType) =>
		Source.StartActivity("ssh.channel.open", ActivityKind.Client)?.SetTag(CHANNEL_TYPE, Known(channelType));

	/// <summary>Starts the span of one request for a program or a subsystem.</summary>
	/// <param name="request"><see cref="SHELL"/>, <see cref="COMMAND"/> or <see cref="SUBSYSTEM"/>.</param>
	public static Activity? StartSession(string request) =>
		Source.StartActivity("ssh.session.start", ActivityKind.Client)?.SetTag(SESSION_REQUEST, request);

	/// <summary>Marks a span as failed. The message of the error is left out, since it can name the server.</summary>
	public static void Fail(Activity? span, Exception failure)
	{
		span?.SetTag(ERROR_TYPE, ErrorType(failure)).SetStatus(ActivityStatusCode.Error);

		// The reason can be any number the peer chose.
		if (failure is SshException { DisconnectReason: SshDisconnectReason reason })
		{
			span?.SetTag("ssh.disconnect.reason", Enum.IsDefined(reason) ? reason.ToString() : "other");
		}
	}

	/// <summary>Gets the name an error is reported under: its type, which only code decides.</summary>
	public static string ErrorType(Exception failure) => failure.GetType().FullName ?? failure.GetType().Name;

	/// <summary>Records how long a connect took and how it ended.</summary>
	public static void RecordConnect(TimeSpan duration, Exception? failure) =>
		ConnectDuration.Record(duration.TotalSeconds, Outcome(default, failure));

	/// <summary>Counts a connection as open until it ends.</summary>
	public static void CountOpen(Task closed)
	{
		OpenConnections.Add(1);
		_ = closed.ContinueWith(static _ => OpenConnections.Add(-1), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
	}

	public static void CountChannel(string channelType, Exception? failure) =>
		Channels.Add(1, Outcome(new TagList { { CHANNEL_TYPE, Known(channelType) } }, failure));

	public static void CountSession(string request, Exception? failure) =>
		Sessions.Add(1, Outcome(new TagList { { SESSION_REQUEST, request } }, failure));

	public static void CountReconnect(Exception? failure) => Reconnects.Add(1, Outcome(default, failure));

	private static TagList Outcome(TagList tags, Exception? failure)
	{
		if (failure is not null)
		{
			tags.Add(ERROR_TYPE, ErrorType(failure));
		}

		return tags;
	}

	// The channel types of RFC 4254.
	private static string Known(string channelType) =>
		channelType is SshChannelTypes.SESSION or "x11" or "forwarded-tcpip" or "direct-tcpip" ? channelType : "other";
}
