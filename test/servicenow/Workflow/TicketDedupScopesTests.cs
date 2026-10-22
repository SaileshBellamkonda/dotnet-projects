// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Unit tests for <see cref="TicketDedupScopes"/>, the rule that picks the effective scope from the optional scope and the number of assignment groups.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupScopesTests
{
	/// <summary>
	/// Verifies that without a scope, one group (or fewer) is deduplicated within itself.
	/// </summary>
	/// <param name="groupCount">The number of groups.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public void Resolve_WithoutAScopeAndAtMostOneGroup_IsWithinGroup(int groupCount)
	{
		// Act
		TicketDedupScope scope = TicketDedupScopes.Resolve(null, groupCount);

		// Assert
		Assert.Equal(TicketDedupScope.WithinGroup, scope);
	}

	/// <summary>
	/// Verifies that without a scope, two or more groups are deduplicated across the groups only.
	/// </summary>
	/// <param name="groupCount">The number of groups.</param>
	[Theory]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(ServiceNowWorkflowConstants.MAX_ASSIGNMENT_GROUPS)]
	public void Resolve_WithoutAScopeAndSeveralGroups_IsCrossGroup(int groupCount)
	{
		// Act
		TicketDedupScope scope = TicketDedupScopes.Resolve(null, groupCount);

		// Assert
		Assert.Equal(TicketDedupScope.CrossGroup, scope);
	}

	/// <summary>
	/// Verifies that an explicit scope always wins, whatever the number of groups.
	/// </summary>
	/// <param name="requested">The scope that was asked for.</param>
	/// <param name="groupCount">The number of groups.</param>
	[Theory]
	[InlineData(TicketDedupScope.WithinGroup, 1)]
	[InlineData(TicketDedupScope.WithinGroup, 3)]
	[InlineData(TicketDedupScope.CrossGroup, 2)]
	[InlineData(TicketDedupScope.CrossGroup, 1)]
	[InlineData(TicketDedupScope.All, 1)]
	[InlineData(TicketDedupScope.All, 4)]
	public void Resolve_WithAScope_ReturnsThatScope(TicketDedupScope requested, int groupCount)
	{
		// Act
		TicketDedupScope scope = TicketDedupScopes.Resolve(requested, groupCount);

		// Assert
		Assert.Equal(requested, scope);
	}

	/// <summary>
	/// Verifies the members and values of the scope enum, which are part of the serialized contract.
	/// </summary>
	[Fact]
	public void Scope_HasTheExpectedMembersAndValues()
	{
		// Act
		(string Name, int Value)[] members = [.. Enum.GetValues<TicketDedupScope>().Select(static scope => (scope.ToString(), (int)scope))];

		// Assert
		Assert.Equal([("WithinGroup", 0), ("CrossGroup", 1), ("All", 2)], members);
	}

	/// <summary>
	/// Verifies that the default input leaves the scope open, so that the number of groups decides.
	/// </summary>
	[Fact]
	public void Input_WithoutAScope_LeavesItOpen()
	{
		// Act
		TicketDedupInputV1 input = new("incident", ["Network"], new JsonObject());

		// Assert
		Assert.Null(input.Scope);
	}
}
