// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Sftp.Server.Tests.Doubles;

/// <summary>Keeps every log entry, whatever its category: the message, its structured values and the exception.</summary>
internal sealed class RecordingLoggerFactory : ILoggerFactory, ILogger
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
	{
		Entries.Enqueue($"{state}");

		return null;
	}

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		string values = state is IEnumerable<KeyValuePair<string, object?>> pairs ? string.Join(' ', pairs.Select(static pair => $"{pair.Value}")) : $"{state}";
		Entries.Enqueue($"{formatter(state, exception)} {values} {exception}");
	}

	public void Dispose()
	{
	}
}
