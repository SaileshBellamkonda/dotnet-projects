// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves <see cref="WorkflowGlobalSteps.RemoveResults"/> takes the global step results out of a stored history record
/// and changes nothing else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GlobalStepHistoryRemovalTests
{
	[Fact]
	public void RemoveResults_ARecordTheEngineWrote_LosesTheMemberAndNothingElse()
	{
		TurnStartedRecord turn = new()
		{
			EventId = -1,
			Timestamp = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
			GlobalResults = [new GlobalStepResult { TaskId = 0, Step = WorkflowGlobalSteps.HASH, Name = "n", Result = "secret-value" }],
		};
		string stored = JsonPayloadSerializer.Default.Serialize(turn)!;
		turn.GlobalResults = null;

		Assert.Equal(JsonPayloadSerializer.Default.Serialize(turn), WorkflowGlobalSteps.RemoveResults(stored));
	}

	[Theory]
	[InlineData("""{"globalResults":[{"result":"v"}],"eventType":"TurnStarted","eventId":-1}""", """{"eventType":"TurnStarted","eventId":-1}""")]
	[InlineData("""{"eventType":"TurnStarted","eventId":-1,"globalResults":[{"result":"v"}]}""", """{"eventType":"TurnStarted","eventId":-1}""")]
	[InlineData("""{ "eventId": -1, "globalResults": [ { "name": "a, \"b\" }" } ], "eventType": "TurnStarted" }""", """{ "eventId": -1, "eventType": "TurnStarted" }""")]
	[InlineData("""{"globalResults":[]}""", """{"globalResults":[]}""")]
	[InlineData("""{"eventType":"turnstarted","GlobalResults":[1],"globalResults":[2]}""", """{"eventType":"turnstarted"}""")]
	[InlineData("""{"globalResults":[1],"eventType":"TurnStarted"}""", """{"eventType":"TurnStarted"}""")]
	[InlineData("""{"eventType":"TurnStarted","globalResults":null,"é":"漢 🚀"}""", """{"eventType":"TurnStarted","é":"漢 🚀"}""")]
	public void RemoveResults_ATurnRecordInAnyLayout_LosesEveryResultMember(string stored, string expected)
		=> Assert.Equal(expected, WorkflowGlobalSteps.RemoveResults(stored));

	[Theory]
	[InlineData("""{"eventType":"StepCompleted","globalResults":[1]}""")]
	[InlineData("""{"eventType":"TurnStarted","eventId":-1}""")]
	[InlineData("""{"eventType":"TurnStarted","nested":{"globalResults":[1]}}""")]
	[InlineData("""{"eventType":"EventRaised","input":"{\"eventType\":\"TurnStarted\",\"globalResults\":[1]}"}""")]
	[InlineData("""["globalResults"]""")]
	[InlineData("not JSON, but it says globalResults")]
	[InlineData("""{"eventType":"TurnStarted","globalResults":[1]} trailing""")]
	[InlineData("")]
	public void RemoveResults_AnythingElse_ComesBackUnchanged(string stored)
		=> Assert.Same(stored, WorkflowGlobalSteps.RemoveResults(stored));
}
