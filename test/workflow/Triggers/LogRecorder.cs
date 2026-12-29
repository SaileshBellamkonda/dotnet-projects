// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Triggers;

/// <summary>Keeps everything the triggers log: the text, and whether an exception came with it.</summary>
internal sealed class LogRecorder : ILoggerProvider
{
	private readonly ConcurrentQueue<(string Text, bool HasException)> _entries = new();

	public IReadOnlyCollection<(string Text, bool HasException)> Entries => _entries;

	public ILogger CreateLogger(string categoryName)
		=> new Logger(this, categoryName.StartsWith("GoldBull.Workflow.Triggers", StringComparison.Ordinal));

	public void Dispose()
	{
	}

	private sealed class Logger(LogRecorder owner, bool records) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => records;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (records)
			{
				owner._entries.Enqueue((formatter(state, exception), exception is not null));
			}
		}
	}
}
