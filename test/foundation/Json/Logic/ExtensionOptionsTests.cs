// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Tests the extension switch of <see cref="JsonLogicEngineOptions"/> and the validation of its limits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExtensionOptionsTests
{
	private static TestOperator Named(string name, params string[] aliases)
		=> new(name, _ => null) { Aliases = aliases };

	[Fact]
	public void EnableExtensions_ShouldBeOffByDefault()
	{
		Assert.False(new JsonLogicEngineOptions().EnableExtensions);
	}

	// The guide says that the constructors reject a limit below one.
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Constructor_WithMaxDepthBelowOne_ShouldThrow(int limit)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new JsonLogicEngine(options: new() { MaxDepth = limit }));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Constructor_WithMaxNodesBelowOne_ShouldThrow(int limit)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new JsonLogicEngine(options: new() { MaxNodes = limit }));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void Constructor_WithMaxWorkBelowOne_ShouldThrow(int limit)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new JsonLogicEngine(options: new() { MaxWork = limit }));
	}

	// Without the switch the extension names are free for custom operators, as they were before the switch existed.
	[Theory]
	[InlineData("val")]
	[InlineData("length")]
	public void Constructor_WithExtensionNameAndExtensionsOff_ShouldAcceptTheOperator(string name)
	{
		JsonLogicEngine engine = new([Named(name)]);

		Assert.True(engine.IsOperator(name));
	}

	[Fact]
	public void Constructor_WithExtensionNameAndExtensionsOn_ShouldThrow()
	{
		Assert.Throws<ArgumentException>("operators", () => new JsonLogicEngine([Named("val")], new() { EnableExtensions = true }));
	}

	[Fact]
	public void Constructor_WithExtensionNameAsAliasAndExtensionsOn_ShouldThrow()
	{
		Assert.Throws<ArgumentException>("operators", () => new JsonLogicEngine([Named("size", "length")], new() { EnableExtensions = true }));
	}

	[Fact]
	public void Constructor_WithOtherNameAndExtensionsOn_ShouldAcceptTheOperator()
	{
		JsonLogicEngine engine = new([Named("size")], new() { EnableExtensions = true });

		Assert.True(engine.IsOperator("size"));
		Assert.True(engine.IsOperator("var"));
	}
}
