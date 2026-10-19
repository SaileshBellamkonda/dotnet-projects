// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Proves the <see cref="SubWorkflowCreatedRecord.Tags"/> property the workflow dispatcher needs to carry a
/// sub-workflow's queryable key/value tags forward onto its new instance — this field does not appear in
/// the golden (<c>test/workflow/Goldens/SubWorkflowCreatedEvent.json</c> was captured from a
/// fixture that left it unset), so its wire shape is asserted directly here rather than via golden comparison.
/// </summary>
public sealed class SubWorkflowCreatedRecordTests
{
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_IncludesTagsWhenSet()
	{
		SubWorkflowCreatedRecord created = new()
		{
			EventId = 7,
			Name = "SomeSubWorkflow",
			Tags = new Dictionary<string, string> { ["env"] = "test" },
		};

		string json = JsonSerializer.Serialize(created, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("test", document.RootElement.GetProperty("tags").GetProperty("env").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsTagsWhenNotSet()
	{
		SubWorkflowCreatedRecord created = new() { EventId = 7 };

		string json = JsonSerializer.Serialize(created, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.False(document.RootElement.TryGetProperty("tags", out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_AsAStoredHistoryEvent_KeepsThatTheInstanceIsHidden()
	{
		SubWorkflowCreatedRecord created = new() { EventId = 7, IsHidden = true };

		string json = JsonPayloadSerializer.Default.Serialize(created)!;
		SubWorkflowCreatedRecord read = Assert.IsType<SubWorkflowCreatedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent)));

		Assert.Contains("\"isHidden\":true", json, StringComparison.Ordinal);
		Assert.True(read.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsIsHiddenWhenFalse()
	{
		string json = JsonPayloadSerializer.Default.Serialize(new SubWorkflowCreatedRecord { EventId = 7 })!;

		Assert.DoesNotContain("isHidden", json, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Deserialize_ARecordWithoutTheFlag_IsNotHidden()
	{
		string json = File.ReadAllText(Path.Combine(GoldBull.Workflow.Serializing.WireFormatGoldenTests._goldensDirectory, "SubWorkflowCreatedEvent.json"));

		SubWorkflowCreatedRecord read = Assert.IsType<SubWorkflowCreatedRecord>(JsonPayloadSerializer.Default.Deserialize(json, typeof(WorkflowEvent)));

		Assert.False(read.IsHidden);
	}
}
