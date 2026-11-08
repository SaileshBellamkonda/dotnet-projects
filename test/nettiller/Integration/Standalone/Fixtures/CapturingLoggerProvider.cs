// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// A logger provider that keeps everything a log entry can show (the formatted message, every structured value, the exception with its inner exceptions and its stack trace) as
/// one text per entry, so that a test can assert what may never appear in any of them.
/// </summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
	private readonly ConcurrentQueue<string> _entries = new();

	/// <summary>Gets the captured entries, in the order they were written.</summary>
	public IReadOnlyList<string> Entries => [.. _entries];

	/// <inheritdoc/>
	public ILogger CreateLogger(string categoryName) => new Capture(categoryName, _entries);

	/// <inheritdoc/>
	public void Dispose()
	{
		// Nothing to release: the entries stay readable after the client that wrote them is gone.
	}

	private sealed class Capture(string category, ConcurrentQueue<string> entries) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			StringBuilder text = new();
			_ = text.Append(CultureInfo.InvariantCulture, $"[{logLevel}] {category} ({eventId.Id} {eventId.Name}): ").AppendLine(formatter(state, exception));
			if (state is IEnumerable<KeyValuePair<string, object?>> values)
			{
				foreach (KeyValuePair<string, object?> value in values)
				{
					_ = text.Append(CultureInfo.InvariantCulture, $"  {value.Key} = {value.Value}").AppendLine();
				}
			}

			if (exception is not null)
			{
				_ = text.AppendLine(exception.ToString());
			}

			entries.Enqueue(text.ToString());
		}
	}
}
