// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Security;

/// <summary>
/// Tests <see cref="WorkflowNamePatterns"/> against the shared vectors in <c>Goldens/WorkflowNamePatternVectors.json</c>.
/// </summary>
/// <remarks>
/// The vectors are data rather than test code so that a store that filters by name in its own language can be held to
/// the same answers. Their expectations follow the pattern rules: <c>*</c> matches any run of characters, <c>?</c>
/// one code point (as PostgreSQL counts characters), everything else is literal, and matching is ordinal.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowNamePatternsTests
{
	private static readonly Dictionary<string, Vector> _vectors = ReadVectors();

	/// <summary>Gets the case descriptions of the shared vectors.</summary>
	/// <value>One row per vector.</value>
	public static TheoryData<string> Cases => [.. _vectors.Keys];

	/// <summary>Gets the case descriptions of the vectors that have no instance id.</summary>
	/// <value>One row per vector.</value>
	public static TheoryData<string> NameCases => [.. _vectors.Values.Where(vector => vector.InstanceId is null).Select(vector => vector.Case)];

	[Theory]
	[MemberData(nameof(Cases))]
	public void IsExecutionAllowed_SharedVector_GivesTheExpectedAnswer(string @case)
	{
		Vector vector = _vectors[@case];

		bool allowed = WorkflowNamePatterns.IsExecutionAllowed(vector.Patterns, vector.Name, vector.InstanceId ?? "instance-1");

		Assert.Equal(vector.Allowed, allowed);
	}

	// A vector without an instance id is about the name alone, so the name check must answer the same.
	[Theory]
	[MemberData(nameof(NameCases))]
	public void IsAllowed_SharedVectorWithoutAnInstanceId_GivesTheExpectedAnswer(string @case)
	{
		Vector vector = _vectors[@case];

		bool allowed = WorkflowNamePatterns.IsAllowed(vector.Patterns, vector.Name);

		Assert.Equal(vector.Allowed, allowed);
	}

	[Theory]
	[InlineData(new string[] { "*" }, true)]
	[InlineData(new string[] { "Orders", "*" }, true)]
	[InlineData(new string[0], false)]
	[InlineData(new string[] { "**" }, false)]
	[InlineData(new string[] { "Orders*" }, false)]
	public void IsUnrestricted_List_IsTrueOnlyWhenItHoldsTheStarPattern(string[] patterns, bool expected)
		=> Assert.Equal(expected, WorkflowNamePatterns.IsUnrestricted(patterns));

	// A backtracking matcher would not finish this one.
	[Fact]
	public void IsAllowed_ManyStarsAgainstALongNameThatDoesNotMatch_ReturnsFalse()
	{
		string pattern = string.Concat(Enumerable.Repeat("*a", 100)) + "*b";

		Assert.False(WorkflowNamePatterns.IsAllowed([pattern], new string('a', 2000)));
	}

	// A null entry matches nothing and is skipped, wherever it stands, so the answer cannot depend on the order of the list.
	[Theory]
	[InlineData("Orders/x", true)]
	[InlineData("Ledger/1", false)]
	public void IsAllowed_ListWithANullEntry_SkipsTheEntryAtAnyPosition(string name, bool expected)
	{
		Assert.Equal(expected, WorkflowNamePatterns.IsAllowed(["Orders/*", null!], name));
		Assert.Equal(expected, WorkflowNamePatterns.IsAllowed([null!, "Orders/*"], name));
		Assert.Equal(expected, WorkflowNamePatterns.IsExecutionAllowed([null!, "Orders/*"], name, "instance-1"));
	}

	[Fact]
	public void IsAllowed_ListWithOnlyANullEntry_AllowsNothing()
		=> Assert.False(WorkflowNamePatterns.IsAllowed([null!], "Orders"));

	[Fact]
	public void IsUnrestricted_NullEntries_AreIgnored()
	{
		Assert.False(WorkflowNamePatterns.IsUnrestricted([null!]));
		Assert.True(WorkflowNamePatterns.IsUnrestricted([null!, "*"]));
		Assert.True(WorkflowNamePatterns.IsAllowed([null!, "*"], "Orders"));
	}

	// The reserved names are repeated in the contract assembly, which cannot reference the engine.
	[Fact]
	public void EntityCallWorkflowName_EqualsTheEngineConstant()
		=> Assert.Equal(WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME, WorkflowNamePatterns.ENTITY_CALL_WORKFLOW_NAME);

	[Fact]
	public void EventRelayWorkflowName_EqualsTheEngineConstant()
		=> Assert.Equal(WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME, WorkflowNamePatterns.EVENT_RELAY_WORKFLOW_NAME);

	[Fact]
	public void Methods_NullArguments_Throw()
	{
		Assert.Throws<ArgumentNullException>("patterns", () => WorkflowNamePatterns.IsUnrestricted(null!));
		Assert.Throws<ArgumentNullException>("patterns", () => WorkflowNamePatterns.IsAllowed(null!, "Orders"));
		Assert.Throws<ArgumentNullException>("name", () => WorkflowNamePatterns.IsAllowed([], null!));
		Assert.Throws<ArgumentNullException>("patterns", () => WorkflowNamePatterns.IsExecutionAllowed(null!, "Orders", "instance-1"));
		Assert.Throws<ArgumentNullException>("name", () => WorkflowNamePatterns.IsExecutionAllowed([], null!, "instance-1"));
		Assert.Throws<ArgumentNullException>("instanceId", () => WorkflowNamePatterns.IsExecutionAllowed([], "Orders", null!));
	}

	private static Dictionary<string, Vector> ReadVectors()
	{
		string path = Path.Combine(AppContext.BaseDirectory, "Goldens", "WorkflowNamePatternVectors.json");

		Vector[] vectors = JsonSerializer.Deserialize<Vector[]>(File.ReadAllText(path), JsonSerializerOptions.Web)!;

		return vectors.ToDictionary(vector => vector.Case, StringComparer.Ordinal);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the JSON serializer.")]
	private sealed record Vector(string Case, string[] Patterns, string Name, bool Allowed, string? InstanceId = null);
}
