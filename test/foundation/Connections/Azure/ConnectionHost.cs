// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Connections.Azure;

/// <summary>A container with the connections of a configuration, which keeps every line that is logged.</summary>
internal sealed class ConnectionHost : IDisposable
{
	private readonly ServiceProvider _services;

	public ConnectionHost(IDictionary<string, string?> settings, Action<IServiceCollection> add)
	{
		ServiceCollection services = new();
		_ = services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(Logs));
		_ = services.AddConnections(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		add(services);
		_services = services.BuildServiceProvider();
	}

	public IServiceProvider Services => _services;

	public RecordingLoggers Logs { get; } = new();

	public void Dispose() => _services.Dispose();

	internal sealed class RecordingLoggers : ILoggerProvider
	{
		public ConcurrentQueue<string> Entries { get; } = new();

		public ILogger CreateLogger(string categoryName) => new Logger(Entries);

		public void Dispose()
		{
			// Holds nothing to release
		}

		private sealed class Logger(ConcurrentQueue<string> entries) : ILogger
		{
			public IDisposable? BeginScope<TState>(TState state)
				where TState : notnull => null;

			public bool IsEnabled(LogLevel logLevel) => true;

			public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
				entries.Enqueue(formatter(state, exception) + " " + exception);
		}
	}
}
