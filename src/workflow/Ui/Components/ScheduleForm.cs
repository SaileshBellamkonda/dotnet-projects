// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// The entries of the schedule dialog, read from a definition and turned into one.
/// </summary>
/// <remarks>
/// Only what the form itself cannot express is checked here; the API judges the definition and says what is wrong.
/// </remarks>
internal sealed class ScheduleForm
{
	/// <summary>The kind of timing that takes a cron expression.</summary>
	public const string CRON = "Cron";

	/// <summary>The kind of timing that takes an interval.</summary>
	public const string INTERVAL = "Interval";

	/// <summary>The overlap policy that ends running instances.</summary>
	public const string TERMINATE_RUNNING = "TerminateRunning";

	/// <summary>How a duration is written.</summary>
	public const string DURATION_HINT = "hours:minutes:seconds, with days in front as in 1.00:00:00";

	// The stored start, end and tags, kept while their entries are untouched: a time entry holds minutes while an interval
	// is counted from the start to the second, and not every tag can be written as a line.
	private DateTime? _storedStart;
	private DateTime? _storedEnd;
	private string? _shownStart;
	private string? _shownEnd;
	private IReadOnlyDictionary<string, string>? _storedTags;
	private string? _shownTags;

	/// <summary>Gets or sets the schedule id.</summary>
	public string? Id { get; set; }

	/// <summary>Gets or sets the workflow name.</summary>
	public string? Name { get; set; }

	/// <summary>Gets or sets the workflow version.</summary>
	public string? Version { get; set; }

	/// <summary>Gets or sets which of <see cref="CRON"/> and <see cref="INTERVAL"/> is used.</summary>
	public string Kind { get; set; } = CRON;

	/// <summary>Gets or sets the cron expression.</summary>
	public string? Cron { get; set; }

	/// <summary>Gets or sets the interval.</summary>
	public string? Interval { get; set; }

	/// <summary>Gets or sets the time zone of the cron expression.</summary>
	public string? TimeZoneId { get; set; } = "UTC";

	/// <summary>Gets or sets the start, in the user's local time.</summary>
	public string? StartAt { get; set; }

	/// <summary>Gets or sets the end, in the user's local time.</summary>
	public string? EndAt { get; set; }

	/// <summary>Gets or sets the overlap policy.</summary>
	public string Overlap { get; set; } = "Skip";

	/// <summary>Gets or sets the catch-up window.</summary>
	public string? CatchUpWindow { get; set; }

	/// <summary>Gets or sets whether the started instances are hidden.</summary>
	public bool IsHidden { get; set; }

	/// <summary>Gets or sets the tags, one <c>key=value</c> on a line.</summary>
	public string? Tags { get; set; }

	/// <summary>Gets or sets the note.</summary>
	public string? Note { get; set; }

	/// <summary>Gets or sets the input as JSON.</summary>
	public string? Input { get; set; }

	/// <summary>Gets or sets the fairness key of the runs.</summary>
	public string? FairnessKey { get; set; }

	/// <summary>Fills the entries from a stored definition.</summary>
	/// <param name="definition">The definition.</param>
	/// <param name="zone">The time zone of the user.</param>
	/// <returns>The form.</returns>
	public static ScheduleForm From(WorkflowScheduleDefinitionModel definition, TimeZoneInfo zone)
	{
		string? start = WorkflowLocalTime.ToInput(definition.StartAt, zone);
		string? end = WorkflowLocalTime.ToInput(definition.EndAt, zone);

		string? lines = definition.Tags is { } stored ? string.Join('\n', stored.Select(static tag => $"{tag.Key}={tag.Value}")) : null;

		return new ScheduleForm
		{
			Id = definition.Id,
			Name = definition.WorkflowName,
			Version = definition.WorkflowVersion,
			Kind = definition.Interval is null ? CRON : INTERVAL,
			Cron = definition.Cron,
			Interval = definition.Interval?.ToString("c", CultureInfo.InvariantCulture),
			TimeZoneId = definition.TimeZoneId,
			StartAt = start,
			EndAt = end,
			Overlap = definition.Overlap,
			CatchUpWindow = definition.CatchUpWindow?.ToString("c", CultureInfo.InvariantCulture),
			IsHidden = definition.IsHidden,
			Tags = lines,
			Note = definition.Note,
			Input = definition.Input,
			FairnessKey = definition.FairnessKey,
			_storedStart = definition.StartAt,
			_storedEnd = definition.EndAt,
			_shownStart = start,
			_shownEnd = end,
			_storedTags = definition.Tags,
			_shownTags = lines,
		};
	}

	/// <summary>Makes a definition of the entries.</summary>
	/// <param name="zone">The time zone of the user.</param>
	/// <param name="definition">The definition, when the entries could be read.</param>
	/// <returns>What is wrong with an entry, or <see langword="null"/>.</returns>
	public string? TryBuild(TimeZoneInfo zone, out WorkflowScheduleDefinitionModel? definition)
	{
		definition = null;
		TimeSpan? interval = null;

		if (Kind == INTERVAL && (!TryReadDuration(Interval, out interval) || interval is null))
		{
			return $"The interval is not a duration. Write it as {DURATION_HINT}.";
		}

		if (!TryReadDuration(CatchUpWindow, out TimeSpan? catchUp))
		{
			return $"The catch-up window is not a duration. Write it as {DURATION_HINT}.";
		}

		if (!TryReadInstant(StartAt, _shownStart, _storedStart, zone, out DateTime? start))
		{
			return "Starts at is not a valid date/time.";
		}

		if (!TryReadInstant(EndAt, _shownEnd, _storedEnd, zone, out DateTime? end))
		{
			return "Ends at is not a valid date/time.";
		}

		if (!JsonInput.TryRead(Input, out _))
		{
			return "The input is not valid JSON.";
		}

		IReadOnlyDictionary<string, string>? tags = _storedTags;

		if (!string.Equals(Tags, _shownTags, StringComparison.Ordinal) && TryReadTags(out tags) is { } wrong)
		{
			return wrong;
		}

		definition = new WorkflowScheduleDefinitionModel
		{
			Id = Id?.Trim() ?? string.Empty,
			WorkflowName = Name ?? string.Empty,
			WorkflowVersion = NullIfBlank(Version),
			Cron = Kind == CRON ? Cron?.Trim() ?? string.Empty : null,
			Interval = interval,
			TimeZoneId = NullIfBlank(TimeZoneId) ?? "UTC",
			StartAt = start,
			EndAt = end,
			Overlap = Overlap,
			CatchUpWindow = catchUp,
			IsHidden = IsHidden,
			Tags = tags,
			Note = NullIfBlank(Note),
			Input = NullIfBlank(Input),
			FairnessKey = NullIfBlank(FairnessKey),
		};

		return null;
	}

	private string? TryReadTags(out IReadOnlyDictionary<string, string>? tags)
	{
		tags = null;
		Dictionary<string, string> read = new(StringComparer.Ordinal);

		foreach (string line in (Tags ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
		{
			int separator = line.IndexOf('=', StringComparison.Ordinal);

			if (separator <= 0 || !read.TryAdd(line[..separator], line[(separator + 1)..]))
			{
				return $"The tag line '{line}' needs the form key=value, with each key once.";
			}
		}

		tags = read.Count > 0 ? read : null;
		return null;
	}

	private static string? NullIfBlank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

	// Only the full form: a bare number would be read as days.
	private static bool TryReadDuration(string? text, out TimeSpan? duration)
	{
		duration = null;

		if (string.IsNullOrWhiteSpace(text))
		{
			return true;
		}

		if (!TimeSpan.TryParseExact(text.Trim(), "c", CultureInfo.InvariantCulture, out TimeSpan read) || !text.Contains(':', StringComparison.Ordinal))
		{
			return false;
		}

		duration = read;
		return true;
	}

	private static bool TryReadInstant(string? text, string? shown, DateTime? stored, TimeZoneInfo zone, out DateTime? instant)
	{
		if (string.Equals(text, shown, StringComparison.Ordinal))
		{
			instant = stored;
			return true;
		}

		bool read = WorkflowLocalTime.TryToUtc(text, zone, out DateTimeOffset? utc);
		instant = utc?.UtcDateTime;
		return read;
	}
}
