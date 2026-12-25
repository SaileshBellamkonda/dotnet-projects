// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Engine;

/// <summary>Proves what the worker registry accepts of steps, labels, descriptions and output schemas, and how a registration is cut to fit.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowWorkerRegistryLimitsTests
{
	// Close to the per schema limit of 64 KiB, so that a few dozen pass a total limit.
	private const int LARGE_SCHEMA = 60_000;

	[Fact]
	public void Steps_AreEmpty_WhenOlderJsonDoesNotNameThem()
	{
		WorkflowWorkerRegistration? registration = JsonSerializer.Deserialize<WorkflowWorkerRegistration>(
			"""{"workerId":"w","heartbeatInterval":"00:00:30","definitions":[]}""", JsonSerializerOptions.Web);

		Assert.NotNull(registration);
		Assert.Empty(registration.Steps);
	}

	[Fact]
	public void Validate_StepsAtTheCountLimit_AreAccepted() =>
		Assert.Null(WorkflowWorkerRegistryLimits.Validate(Registration(steps: Steps(WorkflowWorkerRegistryLimits.MAX_STEPS))));

	[Fact]
	public void Validate_TooManySteps_IsRefused() =>
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: Steps(WorkflowWorkerRegistryLimits.MAX_STEPS + 1))));

	[Fact]
	public void Validate_WithoutAStepList_IsRefused() =>
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration() with { Steps = null! }));

	[Fact]
	public void Validate_AMissingStep_IsRefused() => Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: [null!])));

	[Theory]
	[InlineData("", "V1")]
	[InlineData(" ", "V1")]
	[InlineData("a\nb", "V1")]
	[InlineData("a", "V\t1")]
	[InlineData("a", null)]
	public void Validate_AStepWithAnInvalidNameOrVersion_IsRefused(string name, string? version) =>
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: [new() { Name = name, Version = version! }])));

	[Fact]
	public void Validate_AStepWithATooLongNameOrVersion_IsRefused()
	{
		string text = new('a', WorkflowWorkerRegistryLimits.MAX_NAME_LENGTH + 1);

		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: [Step("a") with { Name = text }])));
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: [Step("a") with { Version = text }])));
	}

	[Fact]
	public void Validate_LabelAndDescriptionAtTheirLimits_AreAccepted()
	{
		string label = new('l', WorkflowWorkerRegistryLimits.MAX_LABEL_LENGTH);
		string description = new('d', WorkflowWorkerRegistryLimits.MAX_DESCRIPTION_LENGTH);

		Assert.Null(WorkflowWorkerRegistryLimits.Validate(Registration(
			definitions: [Definition("a") with { Label = label, Description = description }],
			steps: [Step("a") with { Label = label, Description = description }])));
	}

	[Theory]
	[InlineData(WorkflowWorkerRegistryLimits.MAX_LABEL_LENGTH + 1, 0)]
	[InlineData(0, WorkflowWorkerRegistryLimits.MAX_DESCRIPTION_LENGTH + 1)]
	public void Validate_ATooLongLabelOrDescription_IsRefused(int labelLength, int descriptionLength)
	{
		string label = new('l', labelLength);
		string description = new('d', descriptionLength);

		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(definitions: [Definition("a") with { Label = label, Description = description }])));
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: [Step("a") with { Label = label, Description = description }])));
	}

	[Fact]
	public void Validate_ASchemaOverThePerSchemaLimit_IsRefused()
	{
		string schema = Schema(WorkflowWorkerRegistryLimits.MAX_INPUT_SCHEMA_BYTES);

		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(definitions: [Definition("a") with { OutputSchema = schema }])));
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: [Step("a") with { InputSchema = schema }])));
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: [Step("a") with { OutputSchema = schema }])));
	}

	// The input schemas of the steps and their output schemas each stay below the total; together they pass it.
	[Fact]
	public void Validate_StepSchemasOverTheirTotal_AreRefused() =>
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(steps: Steps(18, Schema(LARGE_SCHEMA), Schema(LARGE_SCHEMA)))));

	// Definitions have one total for their input schemas and one for their output schemas.
	[Fact]
	public void Validate_DefinitionSchemasBelowBothTotals_AreAccepted() =>
		Assert.Null(WorkflowWorkerRegistryLimits.Validate(Registration(definitions: Definitions(17, Schema(LARGE_SCHEMA), Schema(LARGE_SCHEMA)))));

	[Fact]
	public void Validate_DefinitionOutputSchemasOverTheirTotal_AreRefused() =>
		Assert.NotNull(WorkflowWorkerRegistryLimits.Validate(Registration(definitions: Definitions(18, null, Schema(LARGE_SCHEMA)))));

	[Fact]
	public void Fit_DropsStepsThatCannotBeKept_AndThoseBeyondTheCount()
	{
		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(Registration(
			steps: [Step("a\nb"), .. Steps(WorkflowWorkerRegistryLimits.MAX_STEPS + 1)]));

		Assert.Equal(WorkflowWorkerRegistryLimits.MAX_STEPS, fitted.Steps.Count);
		Assert.Equal("0", fitted.Steps[0].Name);
	}

	[Fact]
	public void Fit_LeavesOutATooLongLabelOrDescription()
	{
		string label = new('l', WorkflowWorkerRegistryLimits.MAX_LABEL_LENGTH + 1);
		string description = new('d', WorkflowWorkerRegistryLimits.MAX_DESCRIPTION_LENGTH + 1);

		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(Registration(
			definitions: [Definition("a") with { Label = label, Description = description }],
			steps: [Step("a") with { Label = label, Description = description }]));

		WorkflowDefinitionDescriptor definition = Assert.Single(fitted.Definitions);
		WorkflowStepDescriptor step = Assert.Single(fitted.Steps);
		Assert.Null(definition.Label);
		Assert.Null(definition.Description);
		Assert.Null(step.Label);
		Assert.Null(step.Description);
	}

	[Fact]
	public void Fit_LeavesOutASchemaOverThePerSchemaLimit()
	{
		string schema = Schema(WorkflowWorkerRegistryLimits.MAX_INPUT_SCHEMA_BYTES);

		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(Registration(
			definitions: [Definition("a") with { OutputSchema = schema }],
			steps: [Step("a") with { InputSchema = schema, OutputSchema = schema }]));

		Assert.Null(Assert.Single(fitted.Definitions).OutputSchema);
		WorkflowStepDescriptor step = Assert.Single(fitted.Steps);
		Assert.Null(step.InputSchema);
		Assert.Null(step.OutputSchema);
	}

	[Fact]
	public void Fit_KeepsSchemasUpToTheirTotals()
	{
		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(Registration(
			definitions: Definitions(18, null, Schema(LARGE_SCHEMA)),
			steps: Steps(18, Schema(LARGE_SCHEMA), Schema(LARGE_SCHEMA))));

		Assert.Equal(18, fitted.Definitions.Count);
		Assert.Equal(18, fitted.Steps.Count);
		Assert.InRange(
			fitted.Definitions.Sum(static definition => (long)(definition.OutputSchema?.Length ?? 0)),
			1,
			WorkflowWorkerRegistryLimits.MAX_TOTAL_OUTPUT_SCHEMA_BYTES);
		Assert.InRange(
			fitted.Steps.Sum(static step => (long)(step.InputSchema?.Length ?? 0) + (step.OutputSchema?.Length ?? 0)),
			1,
			WorkflowWorkerRegistryLimits.MAX_TOTAL_STEP_SCHEMA_BYTES);
	}

	// The mark speaks about the input schema, so it goes with that schema and stays when only the output schema goes.
	[Fact]
	public void Fit_ClearsConnectionsMarked_WhenItDropsTheInputSchema()
	{
		string tooLarge = Schema(WorkflowWorkerRegistryLimits.MAX_INPUT_SCHEMA_BYTES);

		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(Registration(
			definitions:
			[
				Definition("dropped") with { InputSchema = tooLarge, ConnectionsMarked = true },
				Definition("kept") with { InputSchema = Schema(10), OutputSchema = tooLarge, ConnectionsMarked = true },
			],
			steps:
			[
				Step("dropped") with { InputSchema = tooLarge, ConnectionsMarked = true },
				Step("kept") with { InputSchema = Schema(10), OutputSchema = tooLarge, ConnectionsMarked = true },
			]));

		Assert.Equal([false, true], fitted.Definitions.Select(static definition => definition.ConnectionsMarked));
		Assert.Equal([false, true], fitted.Steps.Select(static step => step.ConnectionsMarked));
	}

	// The most a worker can register, in text that JSON writes as six bytes a character.
	[Fact]
	public void Fit_TheLargestEntries_StaysBelowTheRequestLimit()
	{
		string name = new('\u00e9', WorkflowWorkerRegistryLimits.MAX_NAME_LENGTH - 4);
		string label = new('\u00e9', WorkflowWorkerRegistryLimits.MAX_LABEL_LENGTH);
		string description = new('\u00e9', WorkflowWorkerRegistryLimits.MAX_DESCRIPTION_LENGTH);
		WorkflowWorkerRegistration registration = Registration(
			definitions:
			[
				.. Enumerable.Range(0, WorkflowWorkerRegistryLimits.MAX_DEFINITIONS).Select(index => Definition(name + index.ToString("D4", CultureInfo.InvariantCulture)) with
				{
					Version = name,
					Label = label,
					Description = description,
				}),
			],
			steps:
			[
				.. Enumerable.Range(0, WorkflowWorkerRegistryLimits.MAX_STEPS).Select(index => Step(name + index.ToString("D4", CultureInfo.InvariantCulture)) with
				{
					Version = name,
					Label = label,
					Description = description,
				}),
			]);

		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(registration);

		Assert.InRange(SerializedBytes(fitted), 1, WorkflowWorkerRegistryLimits.MAX_REQUEST_BYTES - 1);
		Assert.Equal(WorkflowWorkerRegistryLimits.MAX_DEFINITIONS, fitted.Definitions.Count);
		Assert.Equal(WorkflowWorkerRegistryLimits.MAX_STEPS, fitted.Steps.Count);
	}

	// Half a surrogate pair passes every text rule and cannot be measured by encoding it.
	[Fact]
	public void Fit_ATextWithHalfASurrogatePair_IsKept()
	{
		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(Registration(steps: [Step("a") with { Label = "\ud800" }]));

		Assert.Equal("\ud800", Assert.Single(fitted.Steps).Label);
	}

	[Fact]
	public void Fit_OverTheSize_DropsDescriptionsFirst()
	{
		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(SmallRegistration(), 30_000);

		Assert.InRange(SerializedBytes(fitted), 1, 29_999);
		Assert.Contains(fitted.Steps, static step => step.Description is null);
		Assert.All(fitted.Definitions, static definition => Assert.NotNull(definition.InputSchema));
		Assert.All(fitted.Steps, static step => Assert.NotNull(step.InputSchema));
		Assert.Equal(2, fitted.Definitions.Count);
		Assert.Equal(2, fitted.Steps.Count);
	}

	[Fact]
	public void Fit_StillOverTheSize_DropsSchemasNext()
	{
		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(SmallRegistration(), 8_000);

		Assert.InRange(SerializedBytes(fitted), 1, 7_999);
		Assert.All(fitted.Definitions, static definition => Assert.Null(definition.Description));
		Assert.All(fitted.Steps, static step => Assert.Null(step.Description));
		Assert.Contains(fitted.Steps, static step => step.InputSchema is null && !step.ConnectionsMarked);
		Assert.Equal(2, fitted.Definitions.Count);
		Assert.Equal(2, fitted.Steps.Count);
	}

	// A step is given up before a definition. The limits above keep a real registration from ever getting this far.
	[Fact]
	public void Fit_StillOverTheSize_DropsEntriesLast()
	{
		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(SmallRegistration(), 700);

		Assert.InRange(SerializedBytes(fitted), 1, 699);
		Assert.InRange(fitted.Definitions.Count, 1, 2);
		Assert.Empty(fitted.Steps);
		Assert.All(fitted.Definitions, static definition => Assert.Null(definition.InputSchema));
	}

	// Two definitions and two steps, each with about 6000 bytes of description and 3000 of input schema once serialized.
	private static WorkflowWorkerRegistration SmallRegistration()
	{
		string description = new('\u00e9', WorkflowWorkerRegistryLimits.MAX_DESCRIPTION_LENGTH);
		return Registration(
			definitions: [.. Definitions(2, Schema(3_000), null).Select(definition => definition with { Description = description, ConnectionsMarked = true })],
			steps: [.. Steps(2, Schema(3_000), null).Select(step => step with { Description = description, ConnectionsMarked = true })]);
	}

	// With the default encoder, which escapes the most.
	private static int SerializedBytes(WorkflowWorkerRegistration registration) => JsonSerializer.SerializeToUtf8Bytes(registration, JsonSerializerOptions.Web).Length;

	private static string Schema(int textLength) => "{\"title\":\"" + new string('s', textLength) + "\"}";

	private static WorkflowDefinitionDescriptor Definition(string name) => new() { Kind = WorkflowDefinitionKind.Workflow, Name = name };

	private static WorkflowStepDescriptor Step(string name) => new() { Name = name, Version = "V1" };

	private static WorkflowDefinitionDescriptor[] Definitions(int count, string? input, string? output) =>
		[.. Enumerable.Range(0, count).Select(index => Definition(index.ToString(CultureInfo.InvariantCulture)) with { InputSchema = input, OutputSchema = output })];

	private static WorkflowStepDescriptor[] Steps(int count, string? input = null, string? output = null) =>
		[.. Enumerable.Range(0, count).Select(index => Step(index.ToString(CultureInfo.InvariantCulture)) with { InputSchema = input, OutputSchema = output })];

	private static WorkflowWorkerRegistration Registration(
		IReadOnlyList<WorkflowDefinitionDescriptor>? definitions = null, IReadOnlyList<WorkflowStepDescriptor>? steps = null) => new()
		{
			WorkerId = "worker",
			HeartbeatInterval = TimeSpan.FromSeconds(30),
			Definitions = definitions ?? [],
			Steps = steps ?? [],
		};
}
