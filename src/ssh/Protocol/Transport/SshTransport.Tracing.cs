// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Ssh.Protocol.Transport;

// The span and the duration of a key exchange that follows the first: it starts where this side's KEXINIT is written
// and ends on the reading flow. Specification: none (GoldBull design).
public sealed partial class SshTransport
{
	private Activity? _rekeySpan;
	private long _rekeyStarted = -1;

	private void StartRekeyTrace()
	{
		Volatile.Write(ref _rekeyStarted, _options.TimeProvider.GetTimestamp());
		Volatile.Write(ref _rekeySpan, SshTransportTelemetry.StartRekey(IsServer));
	}

	/// <summary>Ends the measurement and the span of a running exchange, if there is one.</summary>
	/// <param name="failure">What ended the connection, or <see langword="null"/> when the exchange finished.</param>
	private void StopRekeyTrace(SshDisconnectedException? failure)
	{
		long started = Interlocked.Exchange(ref _rekeyStarted, -1);

		if (started >= 0)
		{
			SshTransportTelemetry.RecordRekey(_options.TimeProvider.GetElapsedTime(started), IsServer, failure is null ? Algorithms : null, failure);
		}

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
			SshTransportTelemetry.Fail(span, failure.DisconnectReason);
		}

		Activity? current = Activity.Current;
		span.Stop();
		Activity.Current = current;
	}
}
