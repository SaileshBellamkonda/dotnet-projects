// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Tunnels.HttpConnect.Doubles;

/// <summary>Every log message given to it, and every span and measurement of this library while it exists.</summary>
internal sealed class Recorded : ILogger, IDisposable
{
	private const string PREFIX = "GoldBull.Ssh";

	private readonly ConcurrentQueue<string> _lines = new();
	private readonly ActivityListener _activities;
	private readonly MeterListener _meters;

	public Recorded()
	{
		_activities = new ActivityListener
		{
			ShouldListenTo = static source => source.Name.StartsWith(PREFIX, StringComparison.Ordinal),
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
			ActivityStopped = activity => _lines.Enqueue(
				$"{activity.OperationName} {activity.StatusDescription} {string.Join(' ', activity.TagObjects)}"),
		};
		ActivitySource.AddActivityListener(_activities);
		_meters = new MeterListener
		{
			InstrumentPublished = static (instrument, listener) =>
			{
				if (instrument.Meter.Name.StartsWith(PREFIX, StringComparison.Ordinal))
				{
					listener.EnableMeasurementEvents(instrument);
				}
			},
		};
		_meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
			_lines.Enqueue($"{instrument.Meter.Name} {instrument.Name} {value} {string.Join(' ', tags.ToArray())}"));
		_meters.Start();
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		_lines.Enqueue($"{formatter(state, exception)} {exception}");

	/// <summary>
	/// Waits for a line that holds a text, which the endpoint may write after the client has its answer. It fails when
	/// none came in ten seconds.
	/// </summary>
	public async Task UntilAsync(string text, CancellationToken cancellationToken)
	{
		long start = Stopwatch.GetTimestamp();

		while (!_lines.Any(line => line.Contains(text, StringComparison.Ordinal)))
		{
			Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(10), $"No line holds '{text}'.");
			await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
		}
	}

	public override string ToString() => string.Join('\n', _lines);

	public void Dispose()
	{
		_activities.Dispose();
		_meters.Dispose();
	}
}
