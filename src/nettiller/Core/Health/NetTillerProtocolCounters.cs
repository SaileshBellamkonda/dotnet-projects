// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// The counts of each endpoint protocol, which the operation scopes, the leases and the streams of the operation runner feed. A command-line call feeds none.
/// </summary>
/// <param name="timeProvider">The clock of the times and of the windows.</param>
internal sealed class NetTillerProtocolCounters(TimeProvider timeProvider)
{
	/// <summary>The most protocols that are counted by name; a protocol key comes from a request, so their number is not bounded by the registrations.</summary>
	internal const int MAX_PROTOCOLS = 32;

	private const string OTHER_PROTOCOL = "other";

	private readonly Lock _gate = new();

	private readonly Dictionary<string, Counts> _protocols = new(StringComparer.Ordinal);

	internal void EndpointOpened(string protocol) => ChangeActive(protocol, 1);

	internal void EndpointClosed(string protocol) => ChangeActive(protocol, -1);

	internal void StreamOpened(string protocol) => ChangeActiveStreams(protocol, 1);

	internal void StreamClosed(string protocol) => ChangeActiveStreams(protocol, -1);

	/// <summary>Counts the end of a scope of the runner.</summary>
	/// <param name="protocol">The key of the protocol.</param>
	/// <param name="operation">What the scope covered: a typed operation, or a connect step.</param>
	/// <param name="outcome">One of the outcomes of <see cref="NetTillerTelemetryNames"/>.</param>
	/// <param name="connectStepOfAnOperation">Whether the scope is the connect step of a one-shot operation, whose own scope counts the call.</param>
	internal void Finished(string protocol, NetTillerOperation operation, string outcome, bool connectStepOfAnOperation)
	{
		bool succeeded = string.Equals(outcome, NetTillerTelemetryNames.OUTCOME_SUCCESS, StringComparison.Ordinal);
		long now = timeProvider.GetUtcNow().UtcTicks;
		lock (_gate)
		{
			Counts counts = CountsOf(protocol);
			if (operation == NetTillerOperation.Connect && !succeeded)
			{
				counts.ConnectFailures++;
			}

			if (connectStepOfAnOperation)
			{
				return;
			}

			if (operation == NetTillerOperation.Management)
			{
				counts.Operations++;
				counts.Failures += succeeded ? 0 : 1;
			}

			if (succeeded)
			{
				counts.LastSuccess = Math.Max(counts.LastSuccess, now);
				counts.Calls.Add();
			}
			else if (NetTillerHealthCounters.CountsAgainstHealth(outcome))
			{
				counts.LastFailure = Math.Max(counts.LastFailure, now);
				counts.Calls.Add();
				counts.FailedCalls.Add();
			}
		}
	}

	internal IReadOnlyDictionary<string, ProtocolHealth> Snapshot(TimeSpan window)
	{
		lock (_gate)
		{
			return _protocols.Count == 0
				? FrozenDictionary<string, ProtocolHealth>.Empty
				: _protocols.ToFrozenDictionary(
					static entry => entry.Key,
					entry => new ProtocolHealth(
						entry.Key,
						entry.Value.Active,
						entry.Value.ActiveStreams,
						entry.Value.Operations,
						entry.Value.Failures,
						entry.Value.ConnectFailures,
						TimeOf(entry.Value.LastSuccess),
						TimeOf(entry.Value.LastFailure))
					{
						CallsWithin = entry.Value.Calls.Sum(window),
						FailedCallsWithin = entry.Value.FailedCalls.Sum(window),
					},
					StringComparer.Ordinal);
		}
	}

	private static DateTimeOffset? TimeOf(long ticks) => ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);

	private void ChangeActive(string protocol, int delta)
	{
		lock (_gate)
		{
			CountsOf(protocol).Active += delta;
		}
	}

	private void ChangeActiveStreams(string protocol, int delta)
	{
		lock (_gate)
		{
			CountsOf(protocol).ActiveStreams += delta;
		}
	}

	// Called under the gate.
	private Counts CountsOf(string protocol)
	{
		if (!_protocols.ContainsKey(protocol) && _protocols.Count >= MAX_PROTOCOLS)
		{
			protocol = OTHER_PROTOCOL;
		}

		if (!_protocols.TryGetValue(protocol, out Counts? counts))
		{
			counts = new Counts(timeProvider);
			_protocols.Add(protocol, counts);
		}

		return counts;
	}

	private sealed class Counts(TimeProvider timeProvider)
	{
		public int Active { get; set; }

		public int ActiveStreams { get; set; }

		public long Operations { get; set; }

		public long Failures { get; set; }

		public long ConnectFailures { get; set; }

		public long LastSuccess { get; set; }

		public long LastFailure { get; set; }

		public RollingEventCounter Calls { get; } = new(timeProvider);

		public RollingEventCounter FailedCalls { get; } = new(timeProvider);
	}
}
