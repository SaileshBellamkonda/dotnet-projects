// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// An <see cref="ILogger"/> that records every message, so tests can assert what was (and was not) logged.
/// </summary>
/// <remarks>
/// <see cref="CreateLogger"/> hands out loggers for named categories that record into the same list, tagged with the category, which lets
/// a test count the lines of several layers together (see <see cref="CapturingLoggerFactory"/>).
/// </remarks>
/// <param name="category">The category recorded with each entry.</param>
internal sealed class CapturingLogger(string category = "") : ILogger
{
	private readonly List<CapturedLog> _entries = [];

	private readonly Lock _sync = new();

	private readonly string _category = category;

	/// <summary>Gets a snapshot of the recorded entries, in order.</summary>
	public IReadOnlyList<CapturedLog> Entries
	{
		get
		{
			lock (_sync)
			{
				return [.. _entries];
			}
		}
	}

	/// <summary>Gets every recorded message and exception text joined, for "never logged" assertions.</summary>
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

	/// <summary>Creates a logger for a category that records into this instance.</summary>
	/// <param name="categoryName">The category recorded with each entry.</param>
	/// <returns>The logger.</returns>
	public ILogger CreateLogger(string categoryName) => new Category(this, categoryName);

	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		=> Add(_category, logLevel, formatter(state, exception), exception);

	private void Add(string category, LogLevel level, string message, Exception? exception)
	{
		lock (_sync)
		{
			_entries.Add(new CapturedLog(category, level, message, exception));
		}
	}

	private sealed class Category(CapturingLogger owner, string category) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> owner.Add(category, logLevel, formatter(state, exception), exception);
	}
}

/// <summary>
/// One message recorded by <see cref="CapturingLogger"/>.
/// </summary>
/// <param name="Category">The logger category, empty for a logger that was not created by the provider.</param>
/// <param name="Level">The log level.</param>
/// <param name="Message">The formatted message.</param>
/// <param name="Exception">The attached exception, if any.</param>
internal sealed record CapturedLog(string Category, LogLevel Level, string Message, Exception? Exception);
