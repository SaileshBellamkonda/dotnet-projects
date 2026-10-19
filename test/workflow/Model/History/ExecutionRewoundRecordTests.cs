// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.History;

/// <summary>
/// Proves the <see cref="ExecutionRewoundRecord.ParentExecutionId"/>/<see cref="ExecutionRewoundRecord.InstanceId"/>
/// properties the workflow dispatcher needs to chain a rewound sub-workflow back to the parent execution and instance
/// that rewound it — neither field appears in the golden
/// (<c>test/workflow/Goldens/ExecutionRewoundEvent.json</c> was captured from a fixture that left both unset),
/// so their wire shape is asserted directly here rather than via golden comparison.
/// </summary>
public sealed class ExecutionRewoundRecordTests
{
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
	};

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_IncludesParentExecutionIdAndInstanceIdWhenSet()
	{
		ExecutionRewoundRecord rewound = new()
		{
			EventId = 21,
			Reason = "rewind reason",
			ParentExecutionId = "parent-execution",
			InstanceId = "child-instance",
		};

		string json = JsonSerializer.Serialize(rewound, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.Equal("parent-execution", document.RootElement.GetProperty("parentExecutionId").GetString());
		Assert.Equal("child-instance", document.RootElement.GetProperty("instanceId").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Serialize_OmitsParentExecutionIdAndInstanceIdWhenNotSet()
	{
		ExecutionRewoundRecord rewound = new() { EventId = 21, Reason = "rewind reason" };

		string json = JsonSerializer.Serialize(rewound, _options);
		using JsonDocument document = JsonDocument.Parse(json);

		Assert.False(document.RootElement.TryGetProperty("parentExecutionId", out _));
		Assert.False(document.RootElement.TryGetProperty("instanceId", out _));
	}
}
