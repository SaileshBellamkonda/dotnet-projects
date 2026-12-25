// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The rules a schedule definition has to keep. The limits are those of <see cref="WorkflowScheduleLimits"/>, and the tag
/// rules those of a start.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowScheduleValidatorTests
{
	private static readonly WorkflowScheduleDefinition _valid = new() { Id = "nightly", WorkflowName = "Report", Cron = "0 2 * * *" };

	[Theory]
	[InlineData("0 2 * * *")]
	[InlineData("*/15 8-18 * * MON-FRI")]
	[InlineData("0 0 * * THU")]
	[InlineData("@hourly")]
	[InlineData("@daily")]
	public void ACronExpressionOfFiveFieldsOrAMacro_IsAccepted(string cron)
		=> WorkflowScheduleValidator.Validate(_valid with { Cron = cron, TimeZoneId = "Europe/Berlin" });

	[Theory]
	[InlineData("@every_second")]
	[InlineData("@EVERY_SECOND")]
	[InlineData("0 0 2 * * *")]
	[InlineData("H 2 * * *")]
	[InlineData("h 2 * * *")]
	[InlineData("H(0-29) 2 * * *")]
	[InlineData("H/15 * * * *")]
	[InlineData("0 H-5 * * *")]
	[InlineData("0,H * * * *")]
	[InlineData("0 0 * * H")]
	[InlineData("not a cron")]
	[InlineData("61 * * * *")]
	[InlineData("")]
	public void ACronExpressionOutsideTheRules_IsRefused(string cron)
		=> AssertRefused(_valid with { Cron = cron }, "cron");

	[Fact]
	public void AnInterval_IsAccepted()
		=> WorkflowScheduleValidator.Validate(_valid with { Cron = null, Interval = WorkflowScheduleLimits.MinimumInterval });

	[Fact]
	public void BothACronExpressionAndAnInterval_AreRefused()
		=> AssertRefused(_valid with { Interval = TimeSpan.FromHours(1) }, "interval");

	[Fact]
	public void NeitherACronExpressionNorAnInterval_IsRefused()
		=> AssertRefused(_valid with { Cron = null }, "interval");

	[Fact]
	public void AnIntervalUnderAMinute_IsRefused()
		=> AssertRefused(_valid with { Cron = null, Interval = TimeSpan.FromSeconds(59) }, "interval");

	[Theory]
	[InlineData("Mars/Olympus")]
	[InlineData("")]
	public void AnUnknownTimeZone_IsRefused(string zone)
		=> AssertRefused(_valid with { TimeZoneId = zone }, "time zone");

	[Theory]
	[InlineData(59)]
	[InlineData((7 * 24 * 60 * 60) + 1)]
	public void ACatchUpWindowOutsideItsRange_IsRefused(int seconds)
		=> AssertRefused(_valid with { CatchUpWindow = TimeSpan.FromSeconds(seconds) }, "catch-up");

	[Theory]
	[InlineData(60)]
	[InlineData(7 * 24 * 60 * 60)]
	public void ACatchUpWindowAtItsLimits_IsAccepted(int seconds)
		=> WorkflowScheduleValidator.Validate(_valid with { CatchUpWindow = TimeSpan.FromSeconds(seconds) });

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("night ly")]
	[InlineData("night/ly")]
	public void AnIdWithACharacterAnInstanceIdCannotHold_IsRefused(string id)
		=> AssertRefused(_valid with { Id = id }, "id");

	[Fact]
	public void AnIdIsAcceptedUpToItsLimit()
	{
		WorkflowScheduleValidator.Validate(_valid with { Id = new string('s', WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH) });
		AssertRefused(_valid with { Id = new string('s', WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH + 1) }, "id");
	}

	[Fact]
	public void AWorkflowNameOfWhiteSpace_IsRefused()
		=> AssertRefused(_valid with { WorkflowName = " " }, "workflow name");

	[Fact]
	public void AWorkflowNameIsAcceptedUpToItsLimit()
	{
		WorkflowScheduleValidator.Validate(_valid with { WorkflowName = new string('w', WorkflowScheduleLimits.MAX_WORKFLOW_NAME_LENGTH) });
		AssertRefused(_valid with { WorkflowName = new string('w', WorkflowScheduleLimits.MAX_WORKFLOW_NAME_LENGTH + 1) }, "workflow name");
	}

	[Fact]
	public void AWorkflowVersionIsAcceptedUpToItsLimit()
	{
		WorkflowScheduleValidator.Validate(_valid with { WorkflowVersion = new string('1', WorkflowScheduleLimits.MAX_WORKFLOW_VERSION_LENGTH) });
		AssertRefused(_valid with { WorkflowVersion = new string('1', WorkflowScheduleLimits.MAX_WORKFLOW_VERSION_LENGTH + 1) }, "workflow version");
	}

	// Both expressions parse, so only the length tells them apart.
	[Fact]
	public void ACronExpressionIsAcceptedUpToItsLimit()
	{
		string atLimit = $"{string.Join(',', Enumerable.Repeat('0', 124))} 02 * * *";
		string overLimit = $"{string.Join(',', Enumerable.Repeat('0', 125))} 2 * * *";
		Assert.Equal(WorkflowScheduleLimits.MAX_CRON_LENGTH, atLimit.Length);
		Assert.Equal(WorkflowScheduleLimits.MAX_CRON_LENGTH + 1, overLimit.Length);

		WorkflowScheduleValidator.Validate(_valid with { Cron = atLimit });
		AssertRefused(_valid with { Cron = overLimit }, "cron expression");
	}

	[Fact]
	public void ANoteIsAcceptedUpToItsLimit()
	{
		WorkflowScheduleValidator.Validate(_valid with { Note = new string('n', WorkflowScheduleLimits.MAX_NOTE_LENGTH) });
		AssertRefused(_valid with { Note = new string('n', WorkflowScheduleLimits.MAX_NOTE_LENGTH + 1) }, "note");
	}

	// The limit counts UTF-8 bytes: each 'ä' takes two.
	[Fact]
	public void InputIsAcceptedUpToItsLimitInBytes()
	{
		string atLimit = $"\"{new string('ä', (WorkflowScheduleLimits.MAX_INPUT_BYTES - 2) / 2)}\"";

		WorkflowScheduleValidator.Validate(_valid with { Input = atLimit });
		AssertRefused(_valid with { Input = atLimit + " " }, "input");
	}

	[Theory]
	[InlineData("")]
	[InlineData("{")]
	[InlineData("plain text")]
	[InlineData("{} {}")]
	public void InputThatIsNotJson_IsRefused(string input)
		=> AssertRefused(_valid with { Input = input }, "input");

	[Fact]
	public void TheRefusalOfInput_DoesNotRepeatIt()
	{
		ArgumentException exception = AssertRefused(_valid with { Input = "secret-token" }, "input");

		Assert.DoesNotContain("secret-token", exception.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void TagsAreAcceptedUpToTheirLimit()
	{
		Dictionary<string, string> tags = Enumerable.Range(0, WorkflowScheduleLimits.MAX_TAGS).ToDictionary(static index => $"tag{index}", static _ => "value");

		WorkflowScheduleValidator.Validate(_valid with { Tags = tags });
		tags.Add("one-more", "value");
		AssertRefused(_valid with { Tags = tags }, "tag");
	}

	[Theory]
	[InlineData("", 1)]
	[InlineData("a:b", 1)]
	[InlineData("key", 1025)]
	public void ATagThatAStartWouldRefuse_IsRefused(string key, int valueLength)
		=> AssertRefused(_valid with { Tags = new Dictionary<string, string> { [key] = new string('v', valueLength) } }, "tag");

	// Every scheduled start sets these two tags, so a tag of the schedule under either name would be lost.
	[Theory]
	[InlineData(WorkflowScheduleTags.SCHEDULE_ID)]
	[InlineData(WorkflowScheduleTags.SCHEDULE_DUE)]
	public void ATagUnderAReservedName_IsRefused(string key)
		=> AssertRefused(_valid with { Tags = new Dictionary<string, string> { ["team"] = "ops", [key] = "mine" } }, key);

	[Fact]
	public void ATagKeyOverItsLimit_IsRefused()
		=> AssertRefused(_valid with { Tags = new Dictionary<string, string> { [new string('k', 129)] = "value" } }, "tag");

	[Fact]
	public void AnEndBeforeTheStart_IsRefused()
		=> AssertRefused(
			_valid with { StartAt = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc), EndAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
			"end");

	[Fact]
	public void ALocalStartOrEnd_IsRefused()
	{
		DateTime local = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);

		AssertRefused(_valid with { StartAt = local }, "UTC");
		AssertRefused(_valid with { EndAt = local }, "UTC");
	}

	[Fact]
	public void AnUndefinedOverlapPolicy_IsRefused()
		=> AssertRefused(_valid with { Overlap = (WorkflowScheduleOverlapPolicy)99 }, "overlap");

	// The message is what the caller of the client and of the REST API reads, so it has to name what is wrong.
	private static ArgumentException AssertRefused(WorkflowScheduleDefinition definition, string named)
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => WorkflowScheduleValidator.Validate(definition));

		Assert.Contains(named, exception.Message, StringComparison.OrdinalIgnoreCase);
		return exception;
	}
}
