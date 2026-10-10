// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections;
using System.Collections.Concurrent;

namespace GoldBull.Http;

/// <summary>
/// Keeps the text of every message, every structured value, scope and exception of every category, at every level.
/// </summary>
/// <remarks>
/// A list in the structured state (a header is logged as the list of its values) is flattened, so a value nested in one is found
/// by a plain text search.
/// </remarks>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
	private readonly ConcurrentQueue<string> _entries = new();
	private readonly ConcurrentQueue<LogRecord> _records = new();

	/// <summary>Gets every captured text: messages, state pairs, scopes and exceptions.</summary>
	public IReadOnlyCollection<string> Entries => _entries;

	/// <summary>Gets one item per record written, with its formatted message.</summary>
	public IReadOnlyCollection<LogRecord> Records => _records;

	/// <inheritdoc />
	public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _entries, _records);

	/// <inheritdoc />
	public void Dispose()
	{
	}

	/// <summary>One record written to a logger.</summary>
	/// <param name="Category">The category of the logger.</param>
	/// <param name="Level">The level of the record.</param>
	/// <param name="Message">The formatted message.</param>
	internal sealed record LogRecord(string Category, LogLevel Level, string Message);

	private sealed class CapturingLogger(string category, ConcurrentQueue<string> entries, ConcurrentQueue<LogRecord> records) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			Add("scope", state);
			return null;
		}

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			string message = formatter(state, exception);
			records.Enqueue(new LogRecord(category, logLevel, message));
			entries.Enqueue($"{category}: {message} {exception}");
			Add("state", state);
		}

		private void Add(string kind, object? state)
		{
			entries.Enqueue($"{category} {kind}: {state}");
			if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
			{
				foreach (KeyValuePair<string, object?> pair in pairs)
				{
					entries.Enqueue($"{category} {kind}: {pair.Key}={Flatten(pair.Value)}");
				}
			}
		}

		private static string? Flatten(object? value) => value switch
		{
			null => null,
			string text => text,
			IEnumerable many => string.Join(",", many.Cast<object?>().Select(Flatten)),
			_ => value.ToString(),
		};
	}
}
