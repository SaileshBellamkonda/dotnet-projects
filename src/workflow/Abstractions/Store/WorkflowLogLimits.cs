// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// The size limits of the log store, and how an entry is made to fit them.
/// </summary>
/// <remarks>
/// Shared by whatever writes entries and by every <see cref="IWorkflowLogStore"/>, so that an entry is cut the same way
/// wherever it is cut.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowLogLimits
{
	/// <summary>The default for the most UTF-8 bytes one entry's message and exception text keep together.</summary>
	/// <remarks>Also the most the REST API's store plane allows: an append asking for more is cut to it.</remarks>
	public const int DEFAULT_MAX_ENTRY_BYTES = 32 * 1024;

	/// <summary>The default for the most entries one execution keeps.</summary>
	/// <remarks>Also the most the REST API's store plane allows: an append asking for more is cut to it.</remarks>
	public const int DEFAULT_MAX_ENTRIES_PER_EXECUTION = 10_000;

	/// <summary>The event name of the marker that says an execution reached its entry limit.</summary>
	public const string LIMIT_REACHED_EVENT_NAME = "WorkflowLogLimitReached";

	/// <summary>The category of the marker that says an execution reached its entry limit.</summary>
	public const string LIMIT_REACHED_CATEGORY = "GoldBull.Workflow.LogStore";

	/// <summary>The most UTF-8 bytes a category, an event name or a step name keeps.</summary>
	private const int MAX_NAME_BYTES = 1024;

	/// <summary>Makes an entry fit what a store keeps.</summary>
	/// <param name="entry">The entry as written.</param>
	/// <param name="maxEntryBytes">The most UTF-8 bytes the message and the exception text keep together.</param>
	/// <returns>
	/// The entry with its message cut to <paramref name="maxEntryBytes"/>, its exception text cut to what the message
	/// leaves, the NUL characters and unpaired surrogates a store cannot keep replaced, and a level within
	/// <see cref="WorkflowLogLevel"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxEntryBytes"/> is zero or negative.</exception>
	public static WorkflowLogEntry Fit(WorkflowLogEntry entry, int maxEntryBytes)
	{
		ArgumentNullException.ThrowIfNull(entry);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEntryBytes);

		string message = Clip(entry.Message, maxEntryBytes);
		int left = maxEntryBytes - Encoding.UTF8.GetByteCount(message);

		return entry with
		{
			Level = (WorkflowLogLevel)Math.Clamp((int)entry.Level, (int)WorkflowLogLevel.Trace, (int)WorkflowLogLevel.Critical),
			Category = Clip(entry.Category, MAX_NAME_BYTES),
			EventName = entry.EventName is null ? null : Clip(entry.EventName, MAX_NAME_BYTES),
			StepName = entry.StepName is null ? null : Clip(entry.StepName, MAX_NAME_BYTES),
			Message = message,
			ExceptionText = entry.ExceptionText is null || left <= 0 ? null : Clip(entry.ExceptionText, left),
		};
	}

	/// <summary>Builds the marker a store keeps in place of the first entry beyond an execution's limit.</summary>
	/// <param name="maxEntriesPerExecution">The limit that was reached.</param>
	/// <param name="timestamp">When it was reached, in UTC.</param>
	/// <returns>The marker, a warning named <see cref="LIMIT_REACHED_EVENT_NAME"/> that no step wrote.</returns>
	public static WorkflowLogEntry LimitReached(int maxEntriesPerExecution, DateTime timestamp) => new()
	{
		Timestamp = timestamp,
		Level = WorkflowLogLevel.Warning,
		Category = LIMIT_REACHED_CATEGORY,
		EventName = LIMIT_REACHED_EVENT_NAME,
		Message = string.Create(CultureInfo.InvariantCulture, $"This execution reached its limit of {maxEntriesPerExecution} log entries; later entries are not kept."),
	};

	/// <summary>Cuts a text to a number of UTF-8 bytes, never through a character, replacing what cannot be stored.</summary>
	private static string Clip(string? text, int maxBytes)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}

		// A UTF-16 unit is at most three UTF-8 bytes, so a short text with nothing to replace is kept as it is.
		if (text.Length <= maxBytes / 3 && !text.AsSpan().Contains('\0') && !text.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF'))
		{
			return text;
		}

		StringBuilder builder = new(Math.Min(text.Length, maxBytes));
		Span<char> units = stackalloc char[2];
		int used = 0;

		// Enumerating runes already turns an unpaired surrogate into the replacement character.
		foreach (Rune rune in text.EnumerateRunes())
		{
			Rune kept = rune.Value == 0 ? Rune.ReplacementChar : rune;
			used += kept.Utf8SequenceLength;
			if (used > maxBytes)
			{
				break;
			}

			builder.Append(units[..kept.EncodeToUtf16(units)]);
		}

		return builder.ToString();
	}
}
