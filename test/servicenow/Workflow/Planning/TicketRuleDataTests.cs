// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="TicketRuleData"/>, which builds the JSON a comparison rule reads for a ticket.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketRuleDataTests
{
	/// <summary>
	/// Verifies that a dotted field name becomes a nested object, so a rule reads it as a path.
	/// </summary>
	[Fact]
	public void CreateTicket_WithDottedFields_NestsThem()
	{
		// Arrange
		Dictionary<string, string?> record = new()
		{
			["short_description"] = "disk full",
			["cmdb_ci.name"] = "db01",
			["cmdb_ci.sys_id"] = "abc",
		};

		// Act
		JsonObject node = TicketRuleData.CreateTicket(["short_description", "cmdb_ci.name", "cmdb_ci.sys_id"], record, null);

		// Assert
		Assert.Equal("""{"short_description":"disk full","cmdb_ci":{"name":"db01","sys_id":"abc"}}""", node.ToJsonString());
	}

	/// <summary>
	/// Verifies that a field the provider did not return is present as null, and that an unfetched field is not added.
	/// </summary>
	[Fact]
	public void CreateTicket_WithAMissingField_IsNull()
	{
		// Arrange
		Dictionary<string, string?> record = new() { ["number"] = "INC1", ["other"] = "ignored" };

		// Act
		JsonObject node = TicketRuleData.CreateTicket(["number", "short_description"], record, null);

		// Assert
		Assert.Equal("""{"number":"INC1","short_description":null}""", node.ToJsonString());
	}

	/// <summary>
	/// Verifies that the derived values are added under <c>derived</c>, and that without derived values the key is absent.
	/// </summary>
	[Fact]
	public void CreateTicket_WithDerivedValues_AddsThemUnderDerived()
	{
		// Arrange
		Dictionary<string, string?> record = new() { ["number"] = "INC1" };
		Dictionary<string, string> derived = new() { ["body"] = "text", ["code"] = "E42" };

		// Act
		JsonObject with = TicketRuleData.CreateTicket(["number"], record, derived);
		JsonObject without = TicketRuleData.CreateTicket(["number"], record, new Dictionary<string, string>());

		// Assert
		Assert.Equal("""{"number":"INC1","derived":{"body":"text","code":"E42"}}""", with.ToJsonString());
		Assert.Equal("""{"number":"INC1"}""", without.ToJsonString());
	}

	/// <summary>
	/// Verifies that a field named twice is put in once.
	/// </summary>
	[Fact]
	public void CreateTicket_WithARepeatedField_PutsItInOnce()
	{
		// Arrange
		Dictionary<string, string?> record = new() { ["number"] = "INC1" };

		// Act
		JsonObject node = TicketRuleData.CreateTicket(["number", "number"], record, null);

		// Assert
		Assert.Equal("""{"number":"INC1"}""", node.ToJsonString());
	}

	/// <summary>
	/// Verifies that a field that is both a value and the start of another field's dotted name is refused, in either order.
	/// </summary>
	/// <param name="first">The first field.</param>
	/// <param name="second">The second field.</param>
	[Theory]
	[InlineData("cmdb_ci", "cmdb_ci.name")]
	[InlineData("cmdb_ci.name", "cmdb_ci")]
	public void CreateTicket_WithALeafAndAPrefix_Throws(string first, string second)
	{
		// Arrange
		Dictionary<string, string?> record = new() { [first] = "a", [second] = "b" };

		// Act and assert
		Assert.Throws<InvalidOperationException>(() => TicketRuleData.CreateTicket([first, second], record, null));
	}

	/// <summary>
	/// Verifies that a ticket field cannot take the name that holds the derived values.
	/// </summary>
	[Fact]
	public void CreateTicket_WithAFieldNamedDerivedAndDerivedValues_Throws()
	{
		// Arrange
		Dictionary<string, string?> record = new() { ["derived"] = "a" };

		// Act and assert
		Assert.Throws<InvalidOperationException>(() => TicketRuleData.CreateTicket(["derived"], record, new Dictionary<string, string> { ["body"] = "x" }));
	}

	/// <summary>
	/// Verifies that a ticket has no parent after it is built, and none after it was set into a pair and removed, so one object serves every pair it takes part in.
	/// </summary>
	[Fact]
	public void CreateTicket_SetIntoAPairAndRemoved_HasNoParentAndCanBeReused()
	{
		// Arrange
		JsonObject node = TicketRuleData.CreateTicket(["number"], new Dictionary<string, string?> { ["number"] = "INC1" }, null);
		JsonObject first = [];
		JsonObject second = [];

		// Act
		first["primary"] = node;
		Assert.Same(first, node.Parent);
		first.Remove("primary");
		second["candidate"] = node;

		// Assert
		Assert.Same(second, node.Parent);
		second.Remove("candidate");
		Assert.Null(node.Parent);
	}
}
