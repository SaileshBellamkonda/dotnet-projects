// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// A logger provider that keeps every formatted message (and the full text of every exception) in memory, each with the UTC time it was logged at, so a test can scan what the worker
/// logged for secrets and print it when a test fails.
/// </summary>
internal sealed class CapturingLoggerProvider : ILoggerProvider
{
	// The length of the time every captured line starts with (HH:mm:ss.fff).
	private const int TIME_LENGTH = 12;

	private readonly ConcurrentQueue<string> _lines = new();

	/// <summary>Gets every captured line, oldest first.</summary>
	public IReadOnlyList<string> Lines => [.. _lines];

	/// <summary>
	/// Gets the lines that concern one instance, the lines logged between two times (a host of the tests runs one test at a time, so these are what the host did during that test, among
	/// them what the library logged about the connections of the run), and the lines of a level of Warning or above (an aborted session, a lost lock, a failed work item name no instance),
	/// oldest first.
	/// </summary>
	/// <param name="instanceId">The instance id.</param>
	/// <param name="from">The start of the window, as the time of day the lines start with (<c>HH:mm:ss.fff</c>).</param>
	/// <param name="to">The end of the window, as the time of day the lines start with.</param>
	/// <param name="maxLines">The most lines of the window and the most Warning-or-above lines outside it to keep (the first and the latest ones).</param>
	/// <returns>The lines, each with its time.</returns>
	public IReadOnlyList<string> About(string instanceId, string from, string to, int maxLines)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(from);
		ArgumentException.ThrowIfNullOrWhiteSpace(to);

		string[] lines = [.. _lines];
		List<string> window = [];
		List<string> notable = [];
		foreach (string line in lines)
		{
			bool named = line.Contains(instanceId, StringComparison.Ordinal);
			bool inWindow = line.Length > TIME_LENGTH && string.CompareOrdinal(line, 0, from, 0, TIME_LENGTH) >= 0 && string.CompareOrdinal(line, 0, to, 0, TIME_LENGTH) <= 0;
			if (named || inWindow)
			{
				window.Add(line);
			}
			else if (line.Contains(" [Warning] ", StringComparison.Ordinal) || line.Contains(" [Error] ", StringComparison.Ordinal) || line.Contains(" [Critical] ", StringComparison.Ordinal))
			{
				notable.Add(line);
			}
		}

		return [.. window.Take(maxLines), .. notable.Skip(Math.Max(0, notable.Count - maxLines))];
	}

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
			string now = DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
			lines.Enqueue(exception is null
				? string.Create(CultureInfo.InvariantCulture, $"{now} [{logLevel}] {category}: {text}")
				: string.Create(CultureInfo.InvariantCulture, $"{now} [{logLevel}] {category}: {text}{Environment.NewLine}{exception}"));
		}
	}
}
