// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>The spans and metrics of the server.</summary>
/// <remarks>
/// <para>
/// A tag takes a value of this library, an algorithm or method the server knows, a disconnect reason of the
/// specification or the type of an exception; what a peer made up becomes <c>other</c>. No user, host, address, path,
/// command, key, data or error message goes into a span or a metric.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshServerTelemetry
{
	private const string NAME = "GoldBull.Ssh.Server";
	private const string OTHER = "other";
	private const string ERROR_TYPE = "error.type";
	private const string CHANNEL_TYPE = "ssh.channel.type";
	private const string SESSION_REQUEST = "ssh.session.request";
	private const string DISCONNECT_REASON = "ssh.disconnect.reason";
	private const string AUTHENTICATION_METHOD = "ssh.auth.method";

	private static readonly ActivitySource Source = new(NAME);
	private static readonly Meter Instruments = new(NAME);

	private static readonly UpDownCounter<long> OpenConnections =
		Instruments.CreateUpDownCounter<long>("ssh.server.connections", "{connection}", "The connections that are served.");

	private static readonly Counter<long> Refusals =
		Instruments.CreateCounter<long>("ssh.server.connections.refused", "{connection}", "The connections turned away before the key exchange.");

	private static readonly Histogram<double> AcceptDuration = Instruments.CreateHistogram(
		"ssh.server.accept.duration",
		unit: "s",
		description: "The time from the accept until the client is authenticated or given up.",
		tags: null,
		advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60, 300, 600] });

	private static readonly Counter<long> Attempts =
		Instruments.CreateCounter<long>("ssh.server.authentication.attempts", "{attempt}", "The authentication requests that were answered.");

	private static readonly Counter<long> KeyExchanges =
		Instruments.CreateCounter<long>("ssh.server.key_exchanges", "{exchange}", "The key exchanges that completed, the first ones included.");

	private static readonly Counter<long> Channels =
		Instruments.CreateCounter<long>("ssh.server.channels", "{channel}", "The channels that clients asked for.");

	private static readonly Counter<long> Sessions =
		Instruments.CreateCounter<long>("ssh.server.sessions", "{session}", "The programs and subsystems that clients asked for.");

	public static void ConnectionOpened() => OpenConnections.Add(1);

	public static void ConnectionClosed() => OpenConnections.Add(-1);

	public static void CountRefused(SshDisconnectReason reason) => Refusals.Add(1, new TagList { { DISCONNECT_REASON, Known(reason) } });

	public static void CountKeyExchange(string algorithm) => KeyExchanges.Add(1, new TagList { { "ssh.kex.algorithm", algorithm } });

	/// <summary>Counts an answered authentication request.</summary>
	/// <param name="method">The name the client sent.</param>
	/// <param name="known">The names of the methods of the server.</param>
	/// <param name="outcome">How it ended.</param>
	public static void CountAuthentication(string method, IEnumerable<string> known, SshServerAuthenticationDecision outcome) =>
		Attempts.Add(1, new TagList
		{
			{ AUTHENTICATION_METHOD, method == "none" || known.Contains(method, StringComparer.Ordinal) ? method : OTHER },
			{
				"ssh.auth.result",
				outcome switch
				{
					SshServerAuthenticationDecision.Accepted => "success",
					SshServerAuthenticationDecision.Answered => "answered",
					_ => "failure",
				}
			},
		});

	/// <summary>Starts what measures a connection until its client is authenticated.</summary>
	public static SshServerOperation StartAccept(TimeProvider time)
	{
		long started = time.GetTimestamp();
		Activity? span = Source.StartActivity("ssh.accept", ActivityKind.Server)?
			.SetTag("network.protocol.name", "ssh")
			.SetTag("network.protocol.version", "2.0");

		return new SshServerOperation(span, error =>
			AcceptDuration.Record(time.GetElapsedTime(started).TotalSeconds, WithError(default, error)));
	}

	public static Activity? StartAuthentication() => Source.StartActivity("ssh.authenticate", ActivityKind.Server);

	public static SshServerOperation StartChannel(string channelType)
	{
		// The channel types of RFC 4254.
		string known = channelType is SshChannelTypes.SESSION or "x11" or "forwarded-tcpip" or "direct-tcpip" ? channelType : OTHER;
		Activity? span = Source.StartActivity("ssh.channel.open", ActivityKind.Server)?.SetTag(CHANNEL_TYPE, known);

		return new SshServerOperation(span, error => Channels.Add(1, WithError(new TagList { { CHANNEL_TYPE, known } }, error)));
	}

	/// <summary>Starts what measures a request for a program or a subsystem.</summary>
	/// <param name="request">One of the request names of this library.</param>
	public static SshServerOperation StartSession(string request)
	{
		Activity? span = Source.StartActivity("ssh.session.start", ActivityKind.Server)?.SetTag(SESSION_REQUEST, request);

		return new SshServerOperation(span, error => Sessions.Add(1, WithError(new TagList { { SESSION_REQUEST, request } }, error)));
	}

	/// <summary>Gets what names a failure where its message must not go.</summary>
	public static string ErrorType(Exception failure) => failure.GetType().FullName ?? failure.GetType().Name;

	/// <summary>Marks a span as failed, without any text of the failure.</summary>
	public static void Fail(Activity? span, string errorType, SshDisconnectReason? reason = null)
	{
		_ = span?.SetTag(ERROR_TYPE, errorType).SetStatus(ActivityStatusCode.Error);

		if (reason is SshDisconnectReason sent)
		{
			_ = span?.SetTag(DISCONNECT_REASON, Known(sent));
		}
	}

	private static TagList WithError(TagList tags, string? errorType)
	{
		if (errorType is not null)
		{
			tags.Add(ERROR_TYPE, errorType);
		}

		return tags;
	}

	// The reason can be any number the peer chose.
	private static string Known(SshDisconnectReason reason) => Enum.IsDefined(reason) ? reason.ToString() : OTHER;
}
