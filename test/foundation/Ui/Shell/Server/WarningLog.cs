// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ui.Shell.Server;

/// <summary>Keeps what an application logs at warning level or above, so that a test can say that a request logs nothing.</summary>
internal sealed class WarningLog : ILoggerProvider, ILogger
{
	private readonly ConcurrentQueue<string> _entries = new();

	/// <summary>Gets the messages logged so far, in order of arrival.</summary>
	public IReadOnlyCollection<string> Entries => _entries;

	/// <inheritdoc/>
	public ILogger CreateLogger(string categoryName) => this;

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
		=> null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and < LogLevel.None;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		if (IsEnabled(logLevel))
		{
			_entries.Enqueue(formatter(state, exception));
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		// Nothing to release: the entries are read after the application stopped as well.
	}
}
