// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The plain values and the port that a custom field of a server holds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryCustomValueTests
{
	[Theory]
	[InlineData("null", new string[0])]
	[InlineData("\"\"", new string[0])]
	[InlineData("\"netops\"", new[] { "netops" })]
	[InlineData("22", new[] { "22" })]
	[InlineData("true", new[] { "true" })]
	[InlineData("false", new[] { "false" })]
	[InlineData("{ \"value\": \"bgp\", \"label\": \"BGP\" }", new[] { "bgp" })]
	[InlineData("[ \"bgp\", { \"value\": \"ospf\", \"label\": \"OSPF\" }, \"\" ]", new[] { "bgp", "ospf" })]
	public void Read_APlainValue_GivesItsTexts(string json, string[] expected) => Assert.Equal(expected, InventoryCustomValue.Read(Parse(json)));

	[Theory]
	[InlineData("{ \"id\": 4 }")]
	[InlineData("{ \"value\": \"x\" }")]
	[InlineData("{ \"value\": {}, \"label\": \"x\" }")]
	[InlineData("[ [ \"x\" ] ]")]
	[InlineData("\"\\ud800\"")]
	public void Read_SomethingElse_GivesNull(string json) => Assert.Null(InventoryCustomValue.Read(Parse(json)));

	[Theory]
	[InlineData("2222", true, 2222)]
	[InlineData("\"22\"", true, 22)]
	[InlineData("null", true, null)]
	[InlineData("\"\"", true, null)]
	[InlineData("\"ssh\"", false, null)]
	[InlineData("-1", false, null)]
	[InlineData("[ 22, 23 ]", false, null)]
	[InlineData("{ \"id\": 4 }", false, null)]
	public void TryReadPort_AValue_GivesThePortOrRefusesIt(string json, bool read, int? expected)
	{
		bool taken = InventoryCustomValue.TryReadPort(Parse(json), out int? port);

		Assert.Equal(read, taken);
		Assert.Equal(expected, port);
	}

	private static JsonElement Parse(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		return document.RootElement.Clone();
	}
}
