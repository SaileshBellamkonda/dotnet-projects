// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Ssh.Protocol.Transport;

// The span of a key exchange that follows the first: it starts where this side's KEXINIT is written and ends on the
// reading flow. Specification: none (GoldBull design).
public sealed partial class SshTransport
{
	private Activity? _rekeySpan;

	private void StartRekeyTrace() => Volatile.Write(ref _rekeySpan, SshTransportTelemetry.StartRekey(IsServer));

	/// <summary>Ends the span of a running exchange, if there is one.</summary>
	/// <param name="failure">Why the connection ended, or <see langword="null"/> when the exchange finished.</param>
	private void StopRekeyTrace(SshDisconnectReason? failure)
	{
		Activity? span = Interlocked.Exchange(ref _rekeySpan, null);

		if (span is null)
		{
			return;
		}

		if (failure is null)
		{
			SshTransportTelemetry.Describe(span, IsServer, Algorithms!);
		}
		else
		{
			SshTransportTelemetry.Fail(span, failure);
		}

		Activity? current = Activity.Current;
		span.Stop();
		Activity.Current = current;
	}
}
