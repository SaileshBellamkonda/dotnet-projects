// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging.Testing;

/// <summary>
/// One call to <see cref="ILogger.Log{TState}"/> a <see cref="CapturingLogger"/> saw.
/// </summary>
/// <param name="Level">The log level.</param>
/// <param name="EventId">The event id.</param>
/// <param name="Exception">The exception, if any.</param>
/// <param name="Message">The message the formatter rendered, in the culture captured at the call.</param>
/// <param name="Properties">The structured properties of the state, <c>{OriginalFormat}</c> included.</param>
public sealed record CapturedLog(LogLevel Level, EventId EventId, Exception? Exception, string Message, IReadOnlyList<KeyValuePair<string, object?>> Properties)
{
	/// <summary>
	/// Gets the value of a structured property.
	/// </summary>
	/// <param name="name">The property name, compared exactly.</param>
	/// <returns>The value.</returns>
	public object? Property(string name) => Properties.Single(pair => pair.Key == name).Value;

	/// <summary>
	/// Gets the template recorded as <c>{OriginalFormat}</c>.
	/// </summary>
	public string OriginalFormat => (string)Property("{OriginalFormat}")!;
}

/// <summary>
/// An <see cref="ILogger"/> that records the entries it is asked to log and the scopes it is asked to begin.
/// </summary>
/// <remarks>
/// The message is rendered inside <see cref="Log{TState}"/>, which is what a console-style provider does; a provider that
/// batches would render later, and the generated state must give the same text then. Every scope begun is kept as the raw state
/// object, and a scope that is disposed is counted in <see cref="EndedScopes"/>.
/// </remarks>
/// <param name="minimumLevel">The lowest level the logger reports as enabled.</param>
public sealed class CapturingLogger(LogLevel minimumLevel = LogLevel.Trace) : ILogger
{
	private readonly List<CapturedLog> _entries = [];
	private readonly List<object> _scopes = [];

	/// <summary>
	/// Gets the entries captured so far.
	/// </summary>
	public IReadOnlyList<CapturedLog> Entries => _entries;

	/// <summary>
	/// Gets the only entry captured, failing when there is none or more than one.
	/// </summary>
	public CapturedLog OnlyEntry => _entries.Single();

	/// <summary>
	/// Gets how many times <see cref="IsEnabled"/> was asked.
	/// </summary>
	public int IsEnabledCalls { get; private set; }

	/// <summary>
	/// Gets the states of the scopes begun so far.
	/// </summary>
	public IReadOnlyList<object> Scopes => _scopes;

	/// <summary>
	/// Gets how many of the scopes begun have been disposed.
	/// </summary>
	public int EndedScopes { get; private set; }

	/// <inheritdoc />
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull
	{
		_scopes.Add(state);

		return new ScopeToken(this);
	}

	/// <inheritdoc />
	public bool IsEnabled(LogLevel logLevel)
	{
		IsEnabledCalls++;

		return logLevel != LogLevel.None && logLevel >= minimumLevel;
	}

	/// <inheritdoc />
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);

		IReadOnlyList<KeyValuePair<string, object?>> properties = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];

		_entries.Add(new CapturedLog(logLevel, eventId, exception, formatter(state, exception), properties));
	}

	private sealed class ScopeToken(CapturingLogger owner) : IDisposable
	{
		private bool _disposed;

		public void Dispose()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			owner.EndedScopes++;
		}
	}
}
