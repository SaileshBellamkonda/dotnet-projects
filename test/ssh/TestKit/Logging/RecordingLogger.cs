// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.TestKit.Logging;

/// <summary>
/// Keeps every log message and exception text, at every level, so that a test can search them for a secret.
/// </summary>
public sealed class RecordingLogger : ILogger
{
	private readonly ConcurrentQueue<string> _entries = new();

	/// <summary>Gets everything that was logged, as one text.</summary>
	/// <value>One line per message, with the exception when there is one.</value>
	public string Text => string.Join('\n', _entries);

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
	{
		_entries.Enqueue(state.ToString() ?? string.Empty);

		return null;
	}

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);
		_entries.Enqueue($"{formatter(state, exception)} {exception}");
	}
}
