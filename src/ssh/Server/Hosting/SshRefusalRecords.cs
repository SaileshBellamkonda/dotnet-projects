// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>Records the connections that are refused at the accept, before there is a connection to record them.</summary>
/// <remarks>
/// <para>
/// Anyone can bring such a refusal about as fast as they can connect, so for each reason only so many are recorded in a
/// second and only so many wait for the recorder. The next event of that reason says how many were left out, in the
/// property <c>unrecorded</c>. Without that bound a flood would fill the queue of a sink, and a trail that refuses when
/// its queue is full would then refuse everyone.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshRefusalRecords(ISshAuditRecorder? recorder, TimeProvider time, ILogger logger)
{
	private const int MOST_AT_ONCE = 10;
	private static readonly TimeSpan Window = TimeSpan.FromSeconds(1);

	private readonly Lock _gate = new();

	// One for each reason the server refuses with, of which there are few.
	private readonly Dictionary<SshDisconnectReason, Reason> _reasons = [];

	/// <summary>Records a refusal, or counts it as one left out. It returns at once and does not throw.</summary>
	public void Record(EndPoint? remoteEndPoint, SshDisconnectReason reason)
	{
		if (recorder is null)
		{
			return;
		}

		Reason state;
		long unrecorded;

		lock (_gate)
		{
			if (!_reasons.TryGetValue(reason, out state!))
			{
				state = new Reason();
				_reasons.Add(reason, state);
			}

			if (state.Recorded > 0 && time.GetElapsedTime(state.Since) >= Window)
			{
				state.Recorded = 0;
			}

			if (state.Recorded >= MOST_AT_ONCE || state.Waiting >= MOST_AT_ONCE)
			{
				state.Unrecorded++;

				return;
			}

			if (state.Recorded++ == 0)
			{
				state.Since = time.GetTimestamp();
			}

			state.Waiting++;
			unrecorded = state.Unrecorded;
			state.Unrecorded = 0;
		}

		SshAuditEvent refused = new()
		{
			Type = SshAuditEventTypes.CONNECTION,
			Time = time.GetUtcNow(),
			Outcome = SshAuditOutcome.Denied,
			RemoteEndPoint = remoteEndPoint,
			DisconnectReason = reason,
			Properties = unrecorded == 0
				? ReadOnlyDictionary<string, string>.Empty
				: new Dictionary<string, string>(StringComparer.Ordinal) { ["unrecorded"] = unrecorded.ToString(CultureInfo.InvariantCulture) },
		};

		// On a task of its own, so that a recorder that is slow does not slow the accept.
		_ = Task.Run(() => WriteAsync(recorder, refused, state));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recorder is a plug-in, and the connection is refused already.")]
	private async Task WriteAsync(ISshAuditRecorder sink, SshAuditEvent refused, Reason state)
	{
		try
		{
			_ = await sink.RecordAsync(refused).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshServerLog.PluginFailed(logger, "audit recorder", SshServerTelemetry.ErrorType(exception));
		}
		finally
		{
			lock (_gate)
			{
				state.Waiting--;
			}
		}
	}

	private sealed class Reason
	{
		public long Since { get; set; }

		public int Recorded { get; set; }

		public int Waiting { get; set; }

		public long Unrecorded { get; set; }
	}
}
