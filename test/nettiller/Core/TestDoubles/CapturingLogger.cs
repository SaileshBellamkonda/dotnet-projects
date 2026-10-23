// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="ILogger"/> that records every message so tests can assert what was (and was not) logged.
/// </summary>
internal sealed class CapturingLogger : ILogger
{
	private readonly List<CapturedLog> _entries = [];

	private readonly Lock _sync = new();

	/// <summary>Gets a snapshot of the recorded entries, in order.</summary>
	public IReadOnlyList<CapturedLog> Entries
	{
		get
		{
			lock (_sync)
			{
				return [.. _entries];
			}
		}
	}

	/// <summary>Gets every recorded message joined with the exception text, for "never logged" assertions.</summary>
	public string AllText
	{
		get
		{
			lock (_sync)
			{
				return string.Join("\n", _entries.Select(static entry => entry.Message + entry.Exception));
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

		lock (_sync)
		{
			_entries.Add(new CapturedLog(logLevel, formatter(state, exception), exception, eventId));
		}
	}
}

/// <summary>
/// One message recorded by <see cref="CapturingLogger"/>.
/// </summary>
/// <param name="Level">The log level.</param>
/// <param name="Message">The formatted message.</param>
/// <param name="Exception">The attached exception, if any.</param>
/// <param name="EventId">The event id and name of the message.</param>
internal sealed record CapturedLog(LogLevel Level, string Message, Exception? Exception, EventId EventId = default);
