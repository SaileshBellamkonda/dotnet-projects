// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// The spans of the transport, under the activity source <c>GoldBull.Ssh.Protocol</c>. Their tags hold algorithm names
/// and reason codes, which come from this side's registry, and nothing a peer can choose.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshTransportTelemetry
{
	private static readonly ActivitySource Source = new("GoldBull.Ssh.Protocol");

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
		.SetTag("ssh.disconnect.reason", reason?.ToString())
		.SetStatus(ActivityStatusCode.Error);

	private static ActivityKind Kind(bool isServer) => isServer ? ActivityKind.Server : ActivityKind.Client;
}
