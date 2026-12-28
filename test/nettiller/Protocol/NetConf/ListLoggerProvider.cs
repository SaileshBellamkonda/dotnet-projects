// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Keeps every log message, and is its own factory, as this project references no logging package.</summary>
internal sealed class ListLoggerProvider : ILoggerFactory, ILogger
{
	private readonly System.Collections.Concurrent.ConcurrentQueue<(LogLevel Level, string Message)> _entries = new();

	public IEnumerable<(LogLevel Level, string Message)> Entries => _entries;

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => _entries.Enqueue((logLevel, formatter(state, exception)));

	public void Dispose()
	{
	}
}

internal static class ListLoggerServiceCollectionExtensions
{
	public static IServiceCollection AddLogging(this IServiceCollection services, ListLoggerProvider log) =>
		services.AddSingleton<ILoggerFactory>(log).AddSingleton(typeof(ILogger<>), typeof(Logger<>));
}
