// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// A logger that keeps what was logged, with the exception that was passed to it, so that a test can tell that none was.
/// </summary>
internal sealed class ListLogger<T> : ILogger<T>
{
	public List<(LogLevel Level, int EventId, string Text, Exception? Exception)> Entries { get; } = [];

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		Entries.Add((logLevel, eventId.Id, formatter(state, exception), exception));
}
