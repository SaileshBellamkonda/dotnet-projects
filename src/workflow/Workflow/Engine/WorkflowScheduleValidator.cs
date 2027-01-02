// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Checks the definition of a schedule before it is stored.
/// </summary>
/// <remarks>Which workflows a schedule may start is for the client to check.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
internal static class WorkflowScheduleValidator
{
	// The limits that WorkflowClient sets on the tags of a start.
	private const int MAX_TAG_KEY_LENGTH = 128;

	private const int MAX_TAG_VALUE_LENGTH = 1024;

	/// <summary>Refuses a definition that breaks a rule.</summary>
	/// <param name="definition">The definition to check.</param>
	/// <exception cref="ArgumentException">The definition breaks a rule; the message says which and never repeats the input.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
	public static void Validate(WorkflowScheduleDefinition definition)
	{
		ArgumentNullException.ThrowIfNull(definition);

		ValidateId(definition.Id);
		if (string.IsNullOrWhiteSpace(definition.WorkflowName))
		{
			throw Refuse("The workflow name is empty.");
		}

		if (definition.WorkflowName.Length > WorkflowScheduleLimits.MAX_WORKFLOW_NAME_LENGTH)
		{
			throw Refuse($"The workflow name must be at most {WorkflowScheduleLimits.MAX_WORKFLOW_NAME_LENGTH} characters.");
		}

		if (definition.WorkflowVersion?.Length > WorkflowScheduleLimits.MAX_WORKFLOW_VERSION_LENGTH)
		{
			throw Refuse($"The workflow version must be at most {WorkflowScheduleLimits.MAX_WORKFLOW_VERSION_LENGTH} characters.");
		}

		if (definition.Note?.Length > WorkflowScheduleLimits.MAX_NOTE_LENGTH)
		{
			throw Refuse($"The note must be at most {WorkflowScheduleLimits.MAX_NOTE_LENGTH} characters.");
		}

		if (definition.FairnessKey?.Length > WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH)
		{
			throw Refuse($"The fairness key must be at most {WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH} characters.");
		}

		ValidateTiming(definition);
		if (!Enum.IsDefined(definition.Overlap))
		{
			throw Refuse("The overlap policy is not one of the defined values.");
		}

		ValidateInput(definition.Input);
		ValidateTags(definition.Tags);
	}

	// The characters are those of an instance id, because the id becomes part of the instance id of every start.
	private static void ValidateId(string id)
	{
		bool allowed = !string.IsNullOrEmpty(id) && id.Length <= WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH;
		if (allowed)
		{
			foreach (Rune rune in id.EnumerateRunes())
			{
				allowed &= InstanceIdRule.IsAllowed(rune);
			}
		}

		if (!allowed)
		{
			throw Refuse(
				$"The schedule id must be 1 to {WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH} characters, each a Unicode letter, combining mark or decimal digit, or one of '-', '_', ':' and '@'.");
		}
	}

	private static void ValidateTiming(WorkflowScheduleDefinition definition)
	{
		if ((definition.Cron is null) == (definition.Interval is null))
		{
			throw Refuse("Exactly one of a cron expression and an interval must be set.");
		}

		if (definition.Interval is { } interval && interval < WorkflowScheduleLimits.MinimumInterval)
		{
			throw Refuse($"The interval must be at least {WorkflowScheduleLimits.MinimumInterval}.");
		}

		// Measured before it is read, so that an oversize expression is not parsed.
		if (definition.Cron?.Length > WorkflowScheduleLimits.MAX_CRON_LENGTH)
		{
			throw Refuse($"The cron expression must be at most {WorkflowScheduleLimits.MAX_CRON_LENGTH} characters.");
		}

		if (definition.Cron is not null && !WorkflowScheduleCalculator.TryParseCron(definition.Cron, out _, out string? reason))
		{
			throw Refuse(reason);
		}

		if (!TimeZoneExists(definition.TimeZoneId))
		{
			throw Refuse("The time zone is not known; give an IANA time zone id such as Europe/Berlin.");
		}

		if (definition.StartAt?.Kind == DateTimeKind.Local || definition.EndAt?.Kind == DateTimeKind.Local)
		{
			throw Refuse("The start and the end must be in UTC.");
		}

		if (definition.EndAt < definition.StartAt)
		{
			throw Refuse("The end is before the start.");
		}

		if (definition.CatchUpWindow < WorkflowScheduleLimits.MinimumCatchUpWindow || definition.CatchUpWindow > WorkflowScheduleLimits.MaximumCatchUpWindow)
		{
			throw Refuse(
				$"The catch-up window must be from {WorkflowScheduleLimits.MinimumCatchUpWindow} to {WorkflowScheduleLimits.MaximumCatchUpWindow}.");
		}
	}

	private static bool TimeZoneExists(string id)
	{
		if (string.IsNullOrEmpty(id))
		{
			return false;
		}

		try
		{
			_ = TimeZoneInfo.FindSystemTimeZoneById(id);
			return true;
		}
		catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
		{
			return false;
		}
	}

	private static void ValidateInput(string? input)
	{
		if (input is null)
		{
			return;
		}

		// Measured before it is read, so that an oversize input is not parsed.
		if (Encoding.UTF8.GetByteCount(input) > WorkflowScheduleLimits.MAX_INPUT_BYTES)
		{
			throw Refuse($"The input takes more than {WorkflowScheduleLimits.MAX_INPUT_BYTES} bytes.");
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(input);
		}
		catch (JsonException)
		{
			// The parser's message quotes the input, so it is not passed on.
			throw Refuse("The input is not JSON.");
		}
	}

	// The key and value rules are those of a start, which would refuse such a tag at every due time.
	private static void ValidateTags(IReadOnlyDictionary<string, string>? tags)
	{
		if (tags is null)
		{
			return;
		}

		if (tags.Count > WorkflowScheduleLimits.MAX_TAGS)
		{
			throw Refuse($"At most {WorkflowScheduleLimits.MAX_TAGS} tags are allowed; {tags.Count} were given.");
		}

		foreach ((string key, string value) in tags)
		{
			// A start sets these two itself and would overwrite what the schedule says.
			if (key is WorkflowScheduleTags.SCHEDULE_ID or WorkflowScheduleTags.SCHEDULE_DUE)
			{
				throw Refuse(
					$"The tag name '{key}' is reserved: every scheduled start sets '{WorkflowScheduleTags.SCHEDULE_ID}' and '{WorkflowScheduleTags.SCHEDULE_DUE}' itself.");
			}

			if (string.IsNullOrEmpty(key) || key.Length > MAX_TAG_KEY_LENGTH || key.Contains(':', StringComparison.Ordinal))
			{
				throw Refuse($"A tag key must be 1 to {MAX_TAG_KEY_LENGTH} characters and must not contain ':'.");
			}

			if (value is null || value.Length > MAX_TAG_VALUE_LENGTH)
			{
				throw Refuse($"A tag value must be at most {MAX_TAG_VALUE_LENGTH} characters.");
			}
		}
	}

	private static ArgumentException Refuse(string message) => new(message);
}
