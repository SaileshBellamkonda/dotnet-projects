// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.TestDoubles;

/// <summary>
/// An <see cref="ILogger"/> that keeps the formatted text of every entry, including the values of the structured state.
/// </summary>
internal sealed class CapturingLogger : ILogger
{
	/// <summary>Gets the formatted entries, each followed by its state values.</summary>
	internal List<string> Entries { get; } = [];

	/// <inheritdoc />
	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	/// <inheritdoc />
	public bool IsEnabled(LogLevel logLevel) => true;

	/// <inheritdoc />
	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		ArgumentNullException.ThrowIfNull(formatter);

		string values = state is IEnumerable<KeyValuePair<string, object?>> pairs
			? string.Join(';', pairs.Select(static pair => Convert.ToString(pair.Value, CultureInfo.InvariantCulture)))
			: string.Empty;
		Entries.Add($"{formatter(state, exception)}|{values}");
	}
}
