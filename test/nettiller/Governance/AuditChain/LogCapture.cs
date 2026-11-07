// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// What a container logged, as the event id and the level of each entry, so that a test can tell whether the core logged the failure of an audit sink.
/// </summary>
internal sealed class LogCapture
{
	private readonly List<(int EventId, LogLevel Level)> _entries = [];

	/// <summary>Gets the entries that were logged, in order.</summary>
	/// <value>A copy of the entries.</value>
	internal IReadOnlyList<(int EventId, LogLevel Level)> Entries
	{
		get
		{
			lock (_entries)
			{
				return [.. _entries];
			}
		}
	}

	/// <summary>Adds an entry.</summary>
	/// <param name="eventId">The id of the event.</param>
	/// <param name="level">The level.</param>
	internal void Add(int eventId, LogLevel level)
	{
		lock (_entries)
		{
			_entries.Add((eventId, level));
		}
	}
}

/// <summary>
/// The typed logger that a host's logging registration provides, which records the event id and the level of what it is given into a <see cref="LogCapture"/>.
/// </summary>
/// <typeparam name="T">The type whose name is the category.</typeparam>
/// <param name="capture">The recording.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The service provider creates it, once for each ILogger<T> that a component requests.")]
internal sealed class CapturingLogger<T>(LogCapture capture) : ILogger<T>
{
	/// <inheritdoc/>
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
		=> null;

	/// <inheritdoc/>
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc/>
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => capture.Add(eventId.Id, logLevel);
}
