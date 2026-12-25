// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Connections;

/// <summary>Keeps every record of every category, the message and the exception as text.</summary>
internal sealed class CapturingLoggers : ILoggerProvider
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public void AddTo(IServiceCollection services) => services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(this));

	public ILogger CreateLogger(string categoryName) => new Logger(Entries);

	public void Dispose()
	{
		// Holds nothing to release.
	}

	private sealed class Logger(ConcurrentQueue<string> entries) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			entries.Enqueue($"{formatter(state, exception)} {exception}");
	}
}
