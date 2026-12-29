// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Audit.Tests.Doubles;

/// <summary>Keeps every log record with its identifier.</summary>
internal sealed class LogDouble : ILoggerFactory, ILogger
{
	public ConcurrentQueue<(int Id, string Text)> Records { get; } = new();

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		Records.Enqueue((eventId.Id, $"{formatter(state, exception)} {exception}"));

	public void Dispose()
	{
	}
}
