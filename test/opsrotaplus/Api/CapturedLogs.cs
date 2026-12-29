// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Keeps every log entry with its category, message and exception text.
/// </summary>
internal sealed class CapturedLogs : ILoggerProvider
{
	public ConcurrentQueue<(string Category, LogLevel Level, string Text)> Entries { get; } = new();

	public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

	public void Dispose()
	{
	}

	private sealed class Logger(CapturedLogs logs, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			string values = state is IEnumerable<KeyValuePair<string, object?>> pairs ? string.Join('|', pairs.Select(static pair => pair.Value)) : string.Empty;
			logs.Entries.Enqueue((category, logLevel, $"{formatter(state, exception)}|{values}|{exception}"));
		}
	}
}
