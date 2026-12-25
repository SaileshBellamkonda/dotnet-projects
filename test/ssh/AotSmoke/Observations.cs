// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.AotSmoke;

/// <summary>Takes every trace and measurement of the libraries, as an application that collects them does.</summary>
internal sealed class Telemetry : IDisposable
{
	private const string PREFIX = "GoldBull.Ssh.";

	private readonly ConcurrentDictionary<string, bool> _traces = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, bool> _meters = new(StringComparer.Ordinal);
	private readonly ActivityListener _activities;
	private readonly MeterListener _measurements = new();

	public Telemetry()
	{
		_activities = new ActivityListener
		{
			ShouldListenTo = static source => source.Name.StartsWith(PREFIX, StringComparison.Ordinal),
			Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
			ActivityStopped = activity => _traces[activity.Source.Name] = true,
		};
		ActivitySource.AddActivityListener(_activities);
		_measurements.InstrumentPublished = static (instrument, listener) =>
		{
			if (instrument.Meter.Name.StartsWith(PREFIX, StringComparison.Ordinal))
			{
				listener.EnableMeasurementEvents(instrument);
			}
		};
		_measurements.SetMeasurementEventCallback<long>((instrument, _, _, _) => _meters[instrument.Meter.Name] = true);
		_measurements.SetMeasurementEventCallback<int>((instrument, _, _, _) => _meters[instrument.Meter.Name] = true);
		_measurements.SetMeasurementEventCallback<double>((instrument, _, _, _) => _meters[instrument.Meter.Name] = true);
		_measurements.Start();
	}

	public void Report()
	{
		SmokeOutput.Section("telemetry");

		foreach (string name in (string[])["GoldBull.Ssh.Client", "GoldBull.Ssh.Server"])
		{
			SmokeOutput.Check("traces of " + name, _traces.ContainsKey(name));
			SmokeOutput.Check("measurements of " + name, _meters.ContainsKey(name));
		}
	}

	public void Dispose()
	{
		_activities.Dispose();
		_measurements.Dispose();
	}
}

/// <summary>Keeps the audit events of the server with their places in the chain.</summary>
internal sealed class AuditRecorder : ISshAuditSink
{
	private readonly ConcurrentQueue<(string Type, SshAuditChainLink? Link)> _events = new();

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		_events.Enqueue((auditEvent.Type, chain));

		return ValueTask.CompletedTask;
	}

	public void Report()
	{
		(string Type, SshAuditChainLink? Link)[] events = [.. _events];

		SmokeOutput.Section("audit");
		SmokeOutput.Check("the server recorded events", events.Length > 0);
		SmokeOutput.Check("each follows the one before in the chain", events.Zip(events.Skip(1))
			.All(static pair => pair.First.Link is { } before && pair.Second.Link is { } after && after.PreviousDigest.Span.SequenceEqual(before.Digest.Span)));
	}
}
