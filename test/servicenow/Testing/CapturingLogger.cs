// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.ServiceNow.Testing;

/// <summary>
/// An <see cref="ILogger{TCategoryName}"/> that records every message, so tests can assert what was (and was not) logged.
/// </summary>
/// <typeparam name="T">The category type.</typeparam>
public sealed class CapturingLogger<T> : ILogger<T>
{
	private readonly List<(LogLevel Level, string Message, Exception? Exception)> _entries = [];

	private readonly Lock _sync = new();

	/// <summary>
	/// Gets a snapshot of the recorded entries, in order.
	/// </summary>
	/// <value>The level, the formatted message and the exception of each entry.</value>
	public IReadOnlyList<(LogLevel Level, string Message, Exception? Exception)> Entries
	{
		get
		{
			lock (_sync)
			{
				return [.. _entries];
			}
		}
	}

	/// <summary>
	/// Gets every recorded message and exception text joined, for "never logged" assertions.
	/// </summary>
	/// <value>The joined text.</value>
	public string AllText
	{
		get
		{
			lock (_sync)
			{
				return string.Join("\n", _entries.Select(static entry => entry.Message + entry.Exception));
			}
		}
	}

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);

		lock (_sync)
		{
			_entries.Add((logLevel, formatter(state, exception), exception));
		}
	}
}
