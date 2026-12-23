// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Patch;

namespace GoldBull.Json.Tests.Patch;

/// <summary>
/// Input that is built to exhaust memory or the stack: it has to fail with <see cref="JsonPatchException"/>, from the
/// limits of <see cref="JsonPatchOptions"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MergePatchHostileTests
{
	// Built from the inside out, so that the test itself does not recurse.
	private static JsonNode Nested(int levels)
	{
		JsonNode node = new JsonObject();
		for (int level = 1; level < levels; level++)
		{
			node = new JsonObject { ["a"] = node };
		}

		return node;
	}

	private static JsonObject Wide(int count)
	{
		JsonObject node = [];
		for (int index = 0; index < count; index++)
		{
			node.Add(index.ToString(CultureInfo.InvariantCulture), index);
		}

		return node;
	}

	// An assertion on the type alone, so that a failure never prints a deep tree.
	private static void Refused(Action act)
	{
		Exception? error = Record.Exception(act);

		Assert.True(error is JsonPatchException, error?.GetType().Name ?? "no exception");
	}

	[Theory]
	[InlineData(65)]
	[InlineData(100_000)]
	public void Parse_WithAPatchNestedTooDeeply_ShouldFail(int levels)
		=> Refused(() => JsonMergePatch.Parse(Nested(levels)));

	[Theory]
	[InlineData(65)]
	[InlineData(100_000)]
	public void Apply_WithATargetNestedTooDeeply_ShouldFail(int levels)
		=> Refused(() => JsonMergePatch.Parse(Nested(2)).Apply(Nested(levels)));

	[Fact]
	public void Apply_WithASmallerDepthThanThePatchWasReadWith_ShouldFail()
		=> Refused(() => JsonMergePatch.Parse(Nested(5)).Apply(null, new() { MaxDocumentDepth = 4 }));

	[Fact]
	public void Apply_AtTheDepthAllowed_ShouldSucceed()
		=> Assert.True(JsonNode.DeepEquals(Nested(64), JsonMergePatch.Parse(Nested(64)).Apply(Nested(64))));

	[Fact]
	public void Apply_WithOneUnitOfWork_ShouldFail()
		=> Refused(() => JsonMergePatch.Parse(Wide(3)).Apply(Wide(3), new() { MaxWork = 1 }));

	// An object of 200,000 members is within the default limits, and removing all of them does not take quadratic time.
	[Fact]
	public void Apply_WithALargeTarget_ShouldSucceedWithinTheLimitsAndFailBelowThem()
	{
		JsonObject target = Wide(200_000);
		JsonObject removals = [];
		foreach (KeyValuePair<string, JsonNode?> member in target)
		{
			removals.Add(member.Key, null);
		}

		JsonMergePatch patch = JsonMergePatch.Parse(removals);

		Assert.Empty(patch.Apply(target)!.AsObject());
		Refused(() => patch.Apply(target, new() { MaxWork = 100_000 }));
		Refused(() => JsonMergePatch.Parse(new JsonObject()).Apply(target, new() { MaxWork = 100_000 }));
	}

	// A parsed object keeps a repeated name until it is read.
	[Fact]
	public void ARepeatedName_ShouldFail()
	{
		const string TEXT = """{"a":{"b":1,"b":2}}""";

		Refused(() => JsonMergePatch.Parse(JsonNode.Parse(TEXT)));
		Refused(() => JsonMergePatch.Parse(new JsonObject()).Apply(JsonNode.Parse(TEXT)));
	}

	[Fact]
	public void ALimitBelowOne_ShouldBeAnArgumentError()
		=> Assert.Throws<ArgumentOutOfRangeException>(() => JsonMergePatch.Parse(null, new() { MaxDocumentDepth = 0 }));
}
