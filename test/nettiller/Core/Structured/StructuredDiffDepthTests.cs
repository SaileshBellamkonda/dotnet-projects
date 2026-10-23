// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Tests of the nesting limit of the values that a result carries: a subtree that is reported as added, removed or changed is cloned, and the clone is bounded by the depth that the canonical form can hold.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructuredDiffDepthTests
{
	/// <summary>The most levels that the canonical form holds, as the exceptions of the comparison document it: 1,000.</summary>
	private const int LIMIT = 1000;

	/// <summary>Builds a list nested the given number of times, from the inside out so that no recursion is needed.</summary>
	/// <param name="depth">The number of nested lists.</param>
	/// <returns>The outermost list.</returns>
	internal static JsonArray Nest(int depth)
	{
		JsonArray node = [];
		for (int level = 1; level < depth; level++)
		{
			JsonArray outer = [];
			outer.Add(node);
			node = outer;
		}

		return node;
	}

	private static int DepthOf(JsonNode? node)
	{
		int depth = 0;
		JsonNode? current = node;
		while (current is JsonArray list)
		{
			depth++;
			current = list.Count == 0 ? null : list[0];
		}

		return depth;
	}

	/// <summary>A subtree nested deeper than the canonical form can hold is refused with an <see cref="InvalidOperationException"/> where it is reported as changed, added or removed, as it is where it is compared as one unit.</summary>
	/// <param name="shape">Where the deep subtree sits: 0 changed against null, 1 added as a member, 2 removed as a member.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void Compare_WithASubtreeDeeperThanTheLimit_ThrowsInvalidOperationException(int shape)
	{
		// Arrange
		JsonArray deep = Nest(LIMIT + 1);
		JsonNode? oldDocument = shape switch { 0 => null, 1 => new JsonObject(), _ => new JsonObject { ["x"] = deep } };
		JsonNode? newDocument = shape switch { 0 => deep, 1 => new JsonObject { ["x"] = deep }, _ => new JsonObject() };

		// Act & Assert
		_ = Assert.Throws<InvalidOperationException>(() => StructuredDiff.Compare(oldDocument, newDocument));
	}

	/// <summary>A subtree nested exactly as deep as the canonical form can hold is reported with a deep clone, and the patch built from the result holds a clone of it as well.</summary>
	[Fact]
	public void Compare_WithASubtreeAtTheLimit_ReportsAClone()
	{
		// Arrange
		JsonArray deep = Nest(LIMIT);

		// Act
		StructuredDiffResult result = StructuredDiff.Compare(new JsonObject(), new JsonObject { ["x"] = deep });
		JsonArray patch = result.ToJsonPatch();

		// Assert
		JsonNode? reported = result.Changes[0].NewValue;
		Assert.NotSame(deep, reported);
		Assert.Equal(LIMIT, DepthOf(reported));
		JsonNode? inPatch = patch[0]!["value"];
		Assert.NotSame(reported, inPatch);
		Assert.Equal(LIMIT, DepthOf(inPatch));
	}

	/// <summary>The clone of a reported value keeps the options of the nodes it copies, so that a document read with case-insensitive member names still answers to them.</summary>
	[Fact]
	public void Compare_WithAddedNodesThatHoldOptions_KeepsTheOptionsInTheClone()
	{
		// Arrange
		JsonNodeOptions insensitive = new() { PropertyNameCaseInsensitive = true };
		JsonObject added = new(insensitive) { ["Name"] = "eth0", ["Rows"] = new JsonArray(insensitive) { 1, 2 } };

		// Act
		StructuredDiffResult result = StructuredDiff.Compare(new JsonObject(), new JsonObject { ["x"] = added });

		// Assert
		JsonObject clone = result.Changes[0].NewValue!.AsObject();
		Assert.NotSame(added, clone);
		Assert.Equal("eth0", (string?)clone["name"]);
		Assert.Equal(2, clone["rows"]!.AsArray().Count);
		Assert.True(clone.Options?.PropertyNameCaseInsensitive);
		Assert.True(clone["rows"]!.Options?.PropertyNameCaseInsensitive);
	}

	/// <summary>The clone of every kind of scalar is a new node with the same value: strings, numbers of every width, flags and a null member.</summary>
	[Fact]
	public void Compare_WithAddedScalars_ClonesEveryKind()
	{
		// Arrange
		JsonObject added = new()
		{
			["text"] = "a",
			["big"] = 12345678901234567891UL,
			["small"] = 7,
			["fraction"] = 1.5,
			["yes"] = true,
			["no"] = false,
			["nothing"] = null,
			["list"] = new JsonArray(1, "b", null),
		};

		// Act
		JsonNode? clone = StructuredDiff.Compare(null, added).Changes[0].NewValue;

		// Assert
		Assert.NotSame(added, clone);
		Assert.Equal(added.ToJsonString(), clone!.ToJsonString());
		Assert.NotSame(added["list"], clone["list"]);
		Assert.True(StructuredDiff.Compare(added, clone).AreEqual);
	}
}
