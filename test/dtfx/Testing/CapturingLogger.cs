// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.DTFx.Testing;

/// <summary>
/// An <see cref="ILogger{TCategoryName}"/> that keeps every entry it receives.
/// </summary>
/// <typeparam name="T">The logging category type.</typeparam>
public sealed class CapturingLogger<T> : ILogger<T>
{
	private readonly List<LogEntry> _entries = [];

	/// <summary>
	/// Gets the entries logged so far, in order.
	/// </summary>
	/// <value>The logged entries.</value>
	public IReadOnlyList<LogEntry> Entries => _entries;

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
		=> null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);

		_entries.Add(new LogEntry(logLevel, formatter(state, exception), exception));
	}

	/// <summary>
	/// One logged entry.
	/// </summary>
	/// <param name="Level">The log level.</param>
	/// <param name="Message">The formatted message.</param>
	/// <param name="Exception">The exception that was logged, if any.</param>
	[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "The record exists only as an entry of this logger and is named through it.")]
	public sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);
}
