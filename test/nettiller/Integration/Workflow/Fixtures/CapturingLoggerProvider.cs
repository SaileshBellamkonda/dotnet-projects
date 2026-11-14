// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// A logger provider that keeps every formatted message (and the full text of every exception) in memory, so a test can scan what the worker logged for secrets and
/// print it when a test fails.
/// </summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
	private readonly ConcurrentQueue<string> _lines = new();

	/// <summary>Gets every captured line, oldest first.</summary>
	public IReadOnlyList<string> Lines => [.. _lines];

	/// <summary>Gets all captured lines as one text.</summary>
	/// <returns>The lines, one per line of text.</returns>
	public string Text() => string.Join(Environment.NewLine, _lines);

	/// <inheritdoc/>
	public ILogger CreateLogger(string categoryName) => new Capture(categoryName, _lines);

	/// <inheritdoc/>
	public void Dispose()
	{
		// Nothing to release: the lines stay readable after the host is gone.
	}

	private sealed class Capture(string category, ConcurrentQueue<string> lines) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);

			string text = formatter(state, exception);
			lines.Enqueue(exception is null
				? string.Create(CultureInfo.InvariantCulture, $"[{logLevel}] {category}: {text}")
				: string.Create(CultureInfo.InvariantCulture, $"[{logLevel}] {category}: {text}{Environment.NewLine}{exception}"));
		}
	}
}
