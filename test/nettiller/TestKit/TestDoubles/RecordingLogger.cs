// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// An <see cref="ILogger"/> that records the level, the event id and the structured values of every message, so a test can judge what was logged and how it was tagged.
/// </summary>
internal sealed class RecordingLogger : ILogger
{
	private readonly Lock _gate = new();

	private readonly List<LoggedEvent> _events = [];

	/// <summary>Gets a snapshot of the recorded entries, in order.</summary>
	public IReadOnlyList<LoggedEvent> Events
	{
		get
		{
			lock (_gate)
			{
				return [.. _events];
			}
		}
	}

	/// <summary>Gets every message, exception and value joined, for "never logged" assertions.</summary>
	public string AllText
	{
		get
		{
			lock (_gate)
			{
				return string.Join('\n', _events.Select(static entry => entry.Message + entry.Exception + string.Join(';', entry.State.Select(static pair => $"{pair.Key}={pair.Value}"))));
			}
		}
	}

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);

		Dictionary<string, object?> values = new(StringComparer.Ordinal);
		if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
		{
			foreach (KeyValuePair<string, object?> pair in pairs)
			{
				values[pair.Key] = pair.Value;
			}
		}

		lock (_gate)
		{
			_events.Add(new LoggedEvent(logLevel, eventId.Id, eventId.Name, formatter(state, exception), values, exception));
		}
	}
}
