// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>Keeps every log entry, whatever its category.</summary>
internal sealed class RecordingLoggerFactory : ILoggerFactory, ILogger
{
	public ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		Entries.Enqueue((logLevel, $"{formatter(state, exception)} {exception}"));

	public void Dispose()
	{
	}
}
