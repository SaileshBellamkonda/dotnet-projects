// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Rules built to cost too much with the extension operators: the limits of the engine must stop each of them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExtensionHostileTests
{
	private static JsonLogicEngine Engine(int maxWork = 1_000_000, int maxNodes = 10_000)
		=> new(options: new() { EnableExtensions = true, MaxWork = maxWork, MaxNodes = maxNodes });

	[Fact]
	public void Val_WithAVeryLongPath_ShouldBeStoppedByTheWorkLimit()
	{
		const int SEGMENTS = 100_000;
		JsonArray path = new([.. Enumerable.Range(0, SEGMENTS).Select(_ => (JsonNode)"a")]);
		JsonLogicRule rule = Engine(maxWork: SEGMENTS / 2, maxNodes: SEGMENTS * 2).Parse(new JsonObject { ["val"] = path });

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate());

		Assert.Contains("work", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Parse_WithDeeplyNestedTry_ShouldBeRefusedByTheDepthLimit()
	{
		JsonNode rule = 1;
		for (int level = 0; level < 500; level++)
		{
			rule = new JsonObject { ["try"] = new JsonArray(rule, 2) };
		}

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => Engine().Parse(rule));

		Assert.Contains("nested", exception.Message, StringComparison.Ordinal);
	}

	// Each arm that fails costs work, so a long run of failures ends at the limit and not at the last item.
	[Fact]
	public void Try_WhoseArmSpendsTheWork_ShouldNotBeCaught()
	{
		JsonLogicRule rule = Engine(maxWork: 1_000).Parse(
			"""{"try":[{"map":[{"var":"items"},{"try":[{"throw":"x"},0]}]},"fallback"]}""");
		JsonObject data = new() { ["items"] = new JsonArray([.. Enumerable.Range(0, 1_000).Select(number => (JsonNode)number)]) };

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));

		Assert.Contains("work", exception.Message, StringComparison.Ordinal);
		// The place is in the first arm, so the fallback was never tried.
		Assert.StartsWith("/try/0", exception.Path, StringComparison.Ordinal);
	}
}
