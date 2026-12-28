// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Keeps everything every logger writes, the exceptions written with it included.</summary>
internal sealed class RecordingLoggerFactory : ILoggerFactory, ILogger
{
	private readonly ConcurrentQueue<string> _entries = new();

	/// <summary>Gets all entries as one text.</summary>
	public string Text => string.Join('\n', _entries);

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> _entries.Enqueue($"{formatter(state, exception)} {exception}");

	public void Dispose()
	{
		// Nothing is held.
	}
}
