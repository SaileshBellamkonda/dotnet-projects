// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// The spans and metrics of the transport, under the activity source and the meter <c>GoldBull.Ssh.Protocol</c>. Their
/// tags hold algorithm names, reason codes and error types, which come from this side, and nothing a peer can choose.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshTransportTelemetry
{
	private const string NAME = "GoldBull.Ssh.Protocol";

	private static readonly ActivitySource Source = new(NAME);

	/// <summary>Gets the meter of the library, which the channels of a connection report to as well.</summary>
	public static Meter Instruments { get; } = new(NAME);

	private static readonly Histogram<double> HandshakeDuration = Duration(
		"ssh.protocol.handshake.duration",
		"The time from the first byte until the first key exchange is over.");

	private static readonly Histogram<double> RekeyDuration = Duration(
		"ssh.protocol.rekey.duration",
		"The time a later key exchange takes, from this side's KEXINIT on.");

	public static Activity? StartHandshake(bool isServer) => Source.StartActivity("ssh.handshake", Kind(isServer));

	/// <summary>Starts a span that ends elsewhere, without making it the parent of what the starting flow does next.</summary>
	public static Activity? StartRekey(bool isServer)
	{
		Activity? previous = Activity.Current;
		Activity? span = Source.StartActivity("ssh.rekey", Kind(isServer));
		Activity.Current = previous;

		return span;
	}

	public static void Describe(Activity? span, bool isServer, SshNegotiatedAlgorithms algorithms) => span?
		.SetTag("ssh.kex.algorithm", algorithms.KeyExchange)
		.SetTag("ssh.host_key.algorithm", algorithms.HostKey)
		.SetTag("ssh.cipher.send", isServer ? algorithms.CipherServerToClient : algorithms.CipherClientToServer)
		.SetTag("ssh.cipher.receive", isServer ? algorithms.CipherClientToServer : algorithms.CipherServerToClient);

	public static void Fail(Activity? span, SshDisconnectReason? reason) => span?
		.SetTag("ssh.disconnect.reason", reason is SshDisconnectReason given ? Known(given) : null)
		.SetStatus(ActivityStatusCode.Error);

	/// <summary>Records how long the first key exchange took and how it ended.</summary>
	/// <param name="duration">The time it took.</param>
	/// <param name="isServer">The side of the transport.</param>
	/// <param name="algorithms">What was negotiated, unless the handshake failed.</param>
	/// <param name="failure">What ended the connection, when the handshake failed.</param>
	public static void RecordHandshake(TimeSpan duration, bool isServer, SshNegotiatedAlgorithms? algorithms, SshDisconnectedException? failure) =>
		HandshakeDuration.Record(duration.TotalSeconds, Outcome(isServer, algorithms, failure));

	/// <summary>Records how long a later key exchange took and how it ended.</summary>
	/// <param name="duration">The time it took.</param>
	/// <param name="isServer">The side of the transport.</param>
	/// <param name="algorithms">What was negotiated, unless the connection ended during the exchange.</param>
	/// <param name="failure">What ended the connection, when it did.</param>
	public static void RecordRekey(TimeSpan duration, bool isServer, SshNegotiatedAlgorithms? algorithms, SshDisconnectedException? failure) =>
		RekeyDuration.Record(duration.TotalSeconds, Outcome(isServer, algorithms, failure));

	private static Histogram<double> Duration(string name, string description) => Instruments.CreateHistogram(
		name,
		unit: "s",
		description: description,
		tags: null,
		advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.005, 0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2.5, 5, 10, 30, 60] });

	private static TagList Outcome(bool isServer, SshNegotiatedAlgorithms? algorithms, SshDisconnectedException? failure)
	{
		TagList tags = new() { { "ssh.role", isServer ? "server" : "client" } };

		if (failure is null)
		{
			tags.Add("ssh.kex.algorithm", algorithms!.KeyExchange);

			return tags;
		}

		tags.Add("error.type", failure.GetType().FullName);

		if (failure.DisconnectReason is SshDisconnectReason reason)
		{
			tags.Add("ssh.disconnect.reason", Known(reason));
		}

		return tags;
	}

	// The reason can be any number the peer chose.
	private static string Known(SshDisconnectReason reason) => Enum.IsDefined(reason) ? reason.ToString() : "other";

	private static ActivityKind Kind(bool isServer) => isServer ? ActivityKind.Server : ActivityKind.Client;
}
