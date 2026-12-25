// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// A logger that keeps the level and the formatted text of every message.
/// </summary>
/// <typeparam name="T">The category of the logger.</typeparam>
internal sealed class RecordingLogger<T> : ILogger<T>
{
	/// <summary>Gets the messages, in order.</summary>
	public List<(LogLevel Level, string Message)> Messages { get; } = [];

	/// <summary>Gets the event ids of the messages, in order.</summary>
	public List<int> EventIds { get; } = [];

	/// <summary>Gets the event names of the messages, in order.</summary>
	public List<string?> EventNames { get; } = [];

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		EventIds.Add(eventId.Id);
		EventNames.Add(eventId.Name);
		Messages.Add((logLevel, formatter(state, exception)));
	}
}
