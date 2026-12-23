// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests that an engine refuses a custom function whose argument bounds cannot be met.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FunctionRegistrationTests
{
	[Theory]
	[InlineData(-1, 1)]
	[InlineData(-1, int.MaxValue)]
	[InlineData(0, -1)]
	[InlineData(2, 1)]
	[InlineData(int.MaxValue, 0)]
	public void Constructor_WithArgumentBoundsThatCannotBeMet_ShouldThrow(int minimum, int maximum)
	{
		EngineTests.TestFunction function = new("bounds", _ => null) { MinArguments = minimum, MaxArguments = maximum };

		ArgumentOutOfRangeException thrown = Assert.Throws<ArgumentOutOfRangeException>(() => new JmesPathEngine([function]));

		Assert.Equal("functions", thrown.ParamName);
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(0, int.MaxValue)]
	[InlineData(2, 2)]
	[InlineData(1, 3)]
	public void Constructor_WithArgumentBoundsThatCanBeMet_ShouldAcceptTheFunction(int minimum, int maximum)
	{
		EngineTests.TestFunction function = new("bounds", _ => null) { MinArguments = minimum, MaxArguments = maximum };

		JmesPathEngine engine = new([function]);

		Assert.NotNull(engine);
	}

	// The built-in functions that are extensions of this engine are taken, as every built-in name is.
	[Theory]
	[InlineData("round")]
	[InlineData("pow")]
	[InlineData("sqrt")]
	[InlineData("index_of")]
	[InlineData("unique")]
	[InlineData("chunk")]
	[InlineData("range")]
	[InlineData("pick")]
	[InlineData("omit")]
	[InlineData("flatten_deep")]
	public void Constructor_WithTheNameOfAnExtensionFunction_ShouldThrow(string name)
	{
		EngineTests.TestFunction function = new(name, _ => null);

		ArgumentException thrown = Assert.Throws<ArgumentException>(() => new JmesPathEngine([function]));

		Assert.Equal("functions", thrown.ParamName);
	}
}
