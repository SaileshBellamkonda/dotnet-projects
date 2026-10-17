// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the two halves of the change feed's wire format that live in C#: the channel name, which has to equal what
/// <c>WORKFLOW.FN_CHANGE_CHANNEL</c> computes, and the reading of a notification, which has to accept what
/// <c>WORKFLOW.FN_CHANGE_PAYLOAD</c> writes and turn anything else into nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ChangeNotificationsTests
{
	[Theory]
	[InlineData("orders", "workflow_change_0d79c56dca4304d3da747741f74fbc93")]
	[InlineData("héllo hub", "workflow_change_49158c6327fd30d8c0b87aac40477345")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeChannelName_IsThePrefixAndTheMd5OfTheHubAndChange(string hubName, string expected)
	{
		// The expected values are md5("<hub>:change") written out, which is what FN_CHANGE_CHANNEL computes in the database.
		Assert.Equal(expected, ChangeNotifications.ComputeChannelName(hubName));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms",
		Justification = "MD5 is used only to write out, independently of the code under test, the channel name PostgreSQL's MD5() derives for a work-available channel; never for a security purpose.")]
	public void ComputeChannelName_IsNotTheWorkAvailableChannelOfTheSameHub()
	{
		// FN_NOTIFY_CHANNEL: 'workflow_' + md5('<hub>:workflow' or ':entity'). A worker must never wake for a change.
		string workflow = "workflow_" + Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes("orders:workflow")));
		string entity = "workflow_" + Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes("orders:entity")));

		string change = ChangeNotifications.ComputeChannelName("orders");

		Assert.NotEqual(workflow, change);
		Assert.NotEqual(entity, change);
		Assert.Equal("workflow_079b232244c25e57c9afa057bf92eb19", workflow);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeChannelName_FitsAnIdentifier_WhateverTheHubName()
	{
		string channel = ChangeNotifications.ComputeChannelName(new string('x', 255));

		Assert.Equal(48, channel.Length);
		Assert.True(channel.Length <= 63);
		Assert.Matches("^workflow_change_[0-9a-f]{32}$", channel);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ComputeChannelName_WithoutAHub_Throws()
	{
		Assert.Throws<ArgumentNullException>(() => ChangeNotifications.ComputeChannelName(null!));
	}

	[Theory]
	[InlineData("Created", WorkflowChangeKind.Created)]
	[InlineData("Checkpointed", WorkflowChangeKind.Checkpointed)]
	[InlineData("StepClaimed", WorkflowChangeKind.StepClaimed)]
	[InlineData("StepCompleted", WorkflowChangeKind.StepCompleted)]
	[InlineData("StepAbandoned", WorkflowChangeKind.StepAbandoned)]
	[InlineData("ApprovalResolved", WorkflowChangeKind.ApprovalResolved)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryParse_ReadsEveryKindTheDatabaseWrites(string kindName, WorkflowChangeKind expected)
	{
		// The text json_build_object produces, spaces around the colons included.
		string payload = $$"""{"instanceId" : "order-17", "executionId" : "e-1", "kind" : "{{kindName}}"}""";

		WorkflowChange? change = ChangeNotifications.TryParse(payload);

		Assert.Equal(new WorkflowChange { InstanceId = "order-17", ExecutionId = "e-1", Kind = expected }, change);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryParse_ReadsEscapesAndNonAsciiInIds()
	{
		string payload = """{"instanceId" : "@entity@a\"b\\cé 😀", "executionId" : "x\ty", "kind" : "Created"}""";

		WorkflowChange? change = ChangeNotifications.TryParse(payload);

		Assert.NotNull(change);
		Assert.Equal("@entity@a\"b\\cé \U0001F600", change.InstanceId);
		Assert.Equal("x\ty", change.ExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryParse_WithoutAnExecution_ReadsItAsEmpty()
	{
		WorkflowChange? change = ChangeNotifications.TryParse("""{"instanceId":"a","kind":"Checkpointed"}""");

		Assert.NotNull(change);
		Assert.Equal(string.Empty, change.ExecutionId);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("[]")]
	[InlineData("null")]
	[InlineData("42")]
	[InlineData("""{"executionId":"e","kind":"Created"}""")]
	[InlineData("""{"instanceId":"","executionId":"e","kind":"Created"}""")]
	[InlineData("""{"instanceId":7,"executionId":"e","kind":"Created"}""")]
	[InlineData("""{"instanceId":"a","executionId":"e"}""")]
	[InlineData("""{"instanceId":"a","executionId":"e","kind":"SomethingNewer"}""")]
	[InlineData("""{"instanceId":"a","executionId":"e","kind":"ResyncRequired"}""")]
	[InlineData("""{"instanceId":"a","executionId":"e","kind":"created"}""")]
	[InlineData("""{"instanceId":"a","executionId":"e","kind":"Created""")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryParse_WithATextItCannotRead_ReturnsNothing(string? payload)
	{
		Assert.Null(ChangeNotifications.TryParse(payload));
	}
}
