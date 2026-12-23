// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Pins the engine's wire format against the checked-in golden files under <c>Goldens/</c>. Both directions are
/// checked: serialize-and-compare (writer parity) and deserialize-then-reserialize-and-compare (reader parity —
/// the "a persisted row still loads" proof).
/// </summary>
/// <remarks>
/// <para>
/// The goldens are the frozen wire contract, and the engine is held to them field for field. Freeing the wire
/// values is deferred to a later change that regenerates the whole corpus as first-party.
/// </para>
/// <para>
/// Equivalence is semantic (<see cref="JsonNode.DeepEquals(JsonNode?, JsonNode?)"/>), not byte-for-byte — property
/// <em>order</em> was never part of the wire contract; every value (dates, enum casing, null-omission, numeric
/// formatting) is still compared exactly.
/// </para>
/// <para>
/// This is not a duplicate of <see cref="WorkflowEventRecordsTests"/>, which pins the same goldens: that one
/// serializes each fixture through its own concrete, statically-known type under a hand-built
/// <see cref="JsonSerializerOptions"/>. This one goes through the production <c>WorkflowJson</c> singleton and a
/// statically <see cref="WorkflowEvent"/>-typed reference, exercising the real polymorphic converter path a
/// persisted <c>WorkflowMessage.Event</c> takes — and adds the reader half, which catches a field the golden
/// carries but the record silently drops. Writer parity alone never sees that, because the fixture never had the
/// field to begin with.
/// </para>
/// <para>
/// <strong>The one accepted deviation</strong> (<c>ExecutionStartedRecord</c> drops the legacy
/// <c>Correlation</c> + <c>GenerateNewTrace</c>): the goldens carry a <c>generateNewTrace</c> field the engine
/// deliberately does not model. It is stripped from the golden before comparing, and from nothing else — every
/// other field on every other record is compared exactly, so any second divergence fails here rather than hiding
/// behind the first.
/// </para>
/// </remarks>
public sealed class WireFormatGoldenTests
{
	/// <summary>
	/// The legacy field the goldens carry on <c>ExecutionStarted</c> and the engine deliberately drops.
	/// </summary>
	private const string LEGACY_TRACE_FIELD = "generateNewTrace";

	/// <summary>The golden whose comparison <see cref="LEGACY_TRACE_FIELD"/> applies to — and no other.</summary>
	private const string EXECUTION_STARTED_GOLDEN = "ExecutionStartedEvent";

	/// <summary>
	/// The absolute path to the checked-in <c>Goldens/</c> directory, resolved next to the test binary's own output
	/// directory. <c>Goldens/*.json</c> ship there via <c>CopyToOutputDirectory</c> in the csproj — resolving this
	/// via <c>[CallerFilePath]</c> instead breaks once <c>ContinuousIntegrationBuild=true</c> (CI's
	/// own build flag) engages SourceLink's deterministic path mapping, which rewrites the embedded source path to a
	/// placeholder root that does not exist at runtime.
	/// </summary>
	internal static readonly string _goldensDirectory = Path.Combine(AppContext.BaseDirectory, "Goldens");

	public static TheoryData<string> HistoryEventGoldens { get; } = BuildGoldenNames();

	[Theory]
	[MemberData(nameof(HistoryEventGoldens))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Writer_EachEventRecord_MatchesItsGolden(string goldenName)
		=> AssertMatchesGolden(goldenName, ReadGolden(goldenName), Serialize(EngineFixture(goldenName)));

	[Theory]
	[MemberData(nameof(HistoryEventGoldens))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Reader_EachGolden_RoundTripsThroughTheEngineUnchanged(string goldenName)
	{
		string goldenText = ReadGoldenText(goldenName);
		WorkflowEvent roundTripped = JsonSerializer.Deserialize<WorkflowEvent>(goldenText, WorkflowJson.Wire)!;

		AssertMatchesGolden(goldenName, JsonNode.Parse(goldenText)!, Serialize(roundTripped));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Writer_WorkflowMessage_MatchesItsGolden()
		=> AssertMatchesGolden("WorkflowMessage", ReadGolden("WorkflowMessage"), Serialize(BuildWorkflowMessage()));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Reader_WorkflowMessageGolden_RoundTripsThroughTheEngineUnchanged()
	{
		string goldenText = ReadGoldenText("WorkflowMessage");
		WorkflowMessage roundTripped = JsonSerializer.Deserialize<WorkflowMessage>(goldenText, WorkflowJson.Wire)!;

		AssertMatchesGolden("WorkflowMessage", JsonNode.Parse(goldenText)!, Serialize(roundTripped));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Writer_WorkflowSnapshot_MatchesItsGolden()
		=> AssertMatchesGolden("WorkflowSnapshot", ReadGolden("WorkflowSnapshot"), Serialize(BuildWorkflowSnapshot()));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Reader_WorkflowSnapshotGolden_RoundTripsThroughTheEngineUnchanged()
	{
		string goldenText = ReadGoldenText("WorkflowSnapshot");
		WorkflowSnapshot roundTripped = JsonSerializer.Deserialize<WorkflowSnapshot>(goldenText, WorkflowJson.Wire)!;

		AssertMatchesGolden("WorkflowSnapshot", JsonNode.Parse(goldenText)!, Serialize(roundTripped));
	}

	/// <summary>
	/// Guards the gate itself: every golden the corpus contains must actually be exercised somewhere.
	/// </summary>
	/// <remarks>
	/// Without this, adding a golden and forgetting to pair it silently shrinks the gate — the remaining tests
	/// would still pass, and the corpus would advertise more coverage than it has.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryGoldenInTheCorpus_IsCoveredByThisGate()
	{
		// StepResponse and GenericInvocationArray are hosting-layer payload shapes, not engine model types:
		// they have no WorkflowEvent counterpart and are pinned by HostingPayloadParityTests instead.
		// WorkflowNamePatternVectors is no wire shape: it holds the test cases of WorkflowNamePatterns.
		string[] notEngineTypes = ["StepResponse", "GenericInvocationArray", "WorkflowNamePatternVectors"];

		string[] corpus = [.. Directory.EnumerateFiles(_goldensDirectory, "*.json")
			.Select(Path.GetFileNameWithoutExtension)
			.Select(name => name!)
			.Except(notEngineTypes, StringComparer.Ordinal)
			.OrderBy(name => name, StringComparer.Ordinal)];

		string[] covered = [.. WorkflowEventRecordsTests.BuildEngineFixtures().Select(pair => pair.Name)
			.Concat(["WorkflowMessage", "WorkflowSnapshot"])
			.OrderBy(name => name, StringComparer.Ordinal)];

		Assert.Equal(corpus, covered);
	}

	/// <summary>
	/// Guards the one exemption: the legacy trace field may appear only in goldens that carry an
	/// <c>ExecutionStarted</c> record, and nowhere else.
	/// </summary>
	/// <remarks>
	/// <see cref="StripLegacyTraceField"/> removes the field wherever it occurs, which is what makes the nested
	/// case in <c>WorkflowMessage.json</c> work without a hardcoded path. The cost of that generality is that a
	/// future golden gaining a same-named field anywhere would be silently exempted from the gate too. Pinning
	/// the exact occurrence set means that shows up as a failure here instead.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryLegacyTraceFieldOccurrence_IsAccountedFor()
	{
		string[] carryingGoldens = [.. Directory.EnumerateFiles(_goldensDirectory, "*.json")
			.Where(path => File.ReadAllText(path).Contains(LEGACY_TRACE_FIELD, StringComparison.Ordinal))
			.Select(path => Path.GetFileNameWithoutExtension(path)!)
			.OrderBy(name => name, StringComparer.Ordinal)];

		// ExecutionStartedEvent carries it at the root; WorkflowMessage carries it nested under `event`.
		Assert.Equal([EXECUTION_STARTED_GOLDEN, "WorkflowMessage"], carryingGoldens);
	}

	private static void AssertMatchesGolden(string goldenName, JsonNode golden, JsonNode engine)
	{
		// Stripped recursively rather than at a fixed path: the field belongs to the ExecutionStarted record, and
		// that record occurs at the root of one golden and nested under `event` in another. A no-op on every
		// golden that does not carry it, which EveryLegacyTraceFieldOccurrence_IsAccountedFor pins.
		JsonNode comparable = StripLegacyTraceField(golden);

		Assert.True(
			JsonNode.DeepEquals(comparable, engine),
			$"'{goldenName}': the engine no longer matches its golden.\nGolden: {comparable}\nEngine: {engine}");
	}

	private static JsonNode StripLegacyTraceField(JsonNode node)
	{
		JsonNode copy = JsonNode.Parse(node.ToJsonString())!;
		RemoveEverywhere(copy);
		return copy;

		static void RemoveEverywhere(JsonNode? current)
		{
			switch (current)
			{
				case JsonObject jsonObject:
					jsonObject.Remove(LEGACY_TRACE_FIELD);
					foreach (KeyValuePair<string, JsonNode?> property in jsonObject)
					{
						RemoveEverywhere(property.Value);
					}

					break;

				case JsonArray jsonArray:
					foreach (JsonNode? element in jsonArray)
					{
						RemoveEverywhere(element);
					}

					break;

				default:
					break;
			}
		}
	}

	private static JsonNode Serialize<T>(T fixture)
		=> JsonNode.Parse(JsonSerializer.Serialize(fixture, WorkflowJson.WireIndented))!;

	private static string ReadGoldenText(string goldenName)
		=> File.ReadAllText(Path.Combine(_goldensDirectory, $"{goldenName}.json"));

	private static JsonNode ReadGolden(string goldenName) => JsonNode.Parse(ReadGoldenText(goldenName))!;

	private static WorkflowEvent EngineFixture(string goldenName)
		=> WorkflowEventRecordsTests.BuildEngineFixtures().Single(pair => pair.Name == goldenName).Event;

	private static TheoryData<string> BuildGoldenNames()
	{
		TheoryData<string> data = [];
		foreach ((string name, _) in WorkflowEventRecordsTests.BuildEngineFixtures())
		{
			data.Add(name);
		}

		return data;
	}

	/// <summary>Builds the <c>WorkflowMessage</c> the <c>WorkflowMessage</c> golden pins: a checkpoint-enqueued start.</summary>
	private static WorkflowMessage BuildWorkflowMessage() => new()
	{
		Event = new ExecutionStartedRecord
		{
			EventId = 1,
			Input = """{"input":true}""",
			Name = "GoldenTestOrchestration",
			Version = "1.0",
			Timestamp = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		},
		Instance = new WorkflowInstanceId { InstanceId = "golden-instance", ExecutionId = "golden-execution" },
		SequenceNumber = 42,
	};

	/// <summary>Builds the fully-populated <c>WorkflowSnapshot</c> the <c>WorkflowSnapshot</c> golden pins.</summary>
	private static WorkflowSnapshot BuildWorkflowSnapshot() => new()
	{
		Instance = new WorkflowInstanceId { InstanceId = "golden-instance", ExecutionId = "golden-execution" },
		Parent = new ParentWorkflowInfo
		{
			Name = "ParentOrchestration",
			Version = "1.0",
			TaskScheduleId = 3,
			Instance = new WorkflowInstanceId { InstanceId = "golden-parent-instance", ExecutionId = "golden-parent-execution" },
		},
		Name = "GoldenTestOrchestration",
		Version = "1.0",
		Tags = new Dictionary<string, string> { ["env"] = "golden", ["owner"] = "phase-2a" },
		Status = WorkflowStatus.Completed,
		CreatedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
		LastUpdatedTime = new DateTime(2026, 1, 2, 3, 4, 5, 123, DateTimeKind.Utc),
		CompletedTime = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567),
		Input = """{"in":1}""",
		Output = """{"ok":true}""",
		PendingEvents = ["approve", "reject"],
	};

	/// <summary>
	/// The <c>StepResponse</c> the golden of that name pins — shared with
	/// <see cref="HostingPayloadParityTests"/>, which owns the assertions for it.
	/// </summary>
	/// <returns>A response carrying a non-default <see cref="StepCode"/>, an error, and additional data.</returns>
	/// <remarks>
	/// This is a hosting-layer payload shape rather than an engine model type, so it has no fixture in
	/// <see cref="WorkflowEventRecordsTests"/>. It lives here because the golden it pairs with does.
	/// </remarks>
	internal static StepResponse BuildStepResponse() => new()
	{
		Code = StepCode.PartialSuccess,
		Error = "one of three operations failed",
		AdditionalData = new Dictionary<string, object> { ["attempted"] = 3, ["succeeded"] = 2 },
	};
}
