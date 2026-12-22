// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>Keeps everything the server logs, at every level.</summary>
internal sealed class RecordingLoggerFactory : ILoggerFactory, ILogger
{
	public ConcurrentQueue<Entry> Entries { get; } = new();

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
	{
		Entries.Enqueue(new Entry(Render(state), string.Empty));

		return null;
	}

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		Entries.Enqueue(new Entry($"{formatter(state, exception)} {Render(state)}", exception?.ToString() ?? string.Empty));

	public void Dispose()
	{
	}

	private static string Render<TState>(TState state) =>
		state is IEnumerable<KeyValuePair<string, object?>> values
			? string.Join(' ', values.Where(static value => value.Key != "{OriginalFormat}").Select(static value => $"{value.Key}={value.Value}"))
			: state?.ToString() ?? string.Empty;

	/// <summary>One log call: the message with its structured values, and the exception apart from them.</summary>
	internal sealed record Entry(string Message, string Exception)
	{
		public string Everything => $"{Message} {Exception}";
	}
}
