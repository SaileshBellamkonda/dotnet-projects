// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Security;

/// <summary>
/// Tests the contract of API keys that are limited to workflow names.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NamedApiKeyContractTests
{
	// A key store written before name patterns existed sets no names, and its keys must stay unrestricted.
	[Fact]
	public void WorkflowNames_NotSet_IsTheStarPattern()
	{
		Assert.Equal(["*"], Created().WorkflowNames);
		Assert.Equal(["*"], Metadata().WorkflowNames);
	}

	[Fact]
	public void WorkflowNames_Set_IsKept()
	{
		Assert.Equal(["Orders/*"], (Created() with { WorkflowNames = ["Orders/*"] }).WorkflowNames);
		Assert.Empty((Metadata() with { WorkflowNames = [] }).WorkflowNames);
	}

	// The list compares by reference, so a new default list per record would make equal records unequal.
	[Fact]
	public void Equals_RecordsWithoutNames_AreEqual()
	{
		Assert.Equal(Created(), Created());
		Assert.Equal(Metadata(), Metadata());
	}

	[Fact]
	public void IWorkflowNamedApiKeyStore_IsAKeyStore()
		=> Assert.True(typeof(IWorkflowApiKeyStore).IsAssignableFrom(typeof(IWorkflowNamedApiKeyStore)));

	// A new member here would break every existing key store.
	[Fact]
	public void IWorkflowApiKeyStore_Members_AreUnchanged()
		=> Assert.Equal(
			["CreateKeyAsync", "ListKeysAsync", "RevokeKeyAsync", "ValidateKeyAsync"],
			typeof(IWorkflowApiKeyStore).GetMethods().Select(method => method.Name).Order(StringComparer.Ordinal));

	[Fact]
	public void ApiKeyGrant_HoldsScopesAndNames()
	{
		ApiKeyGrant grant = new() { Scopes = "workflow.workflows.read", WorkflowNames = [] };

		Assert.Equal("workflow.workflows.read", grant.Scopes);
		Assert.Empty(grant.WorkflowNames);
	}

	private static ApiKeyCreated Created() => new()
	{
		Id = Guid.Empty,
		HubName = "hub",
		Name = "key",
		RawKey = "raw",
		KeyPrefix = "prefix",
		Scopes = string.Empty,
		CreatedAt = DateTime.UnixEpoch,
	};

	private static ApiKeyMetadata Metadata() => new()
	{
		Id = Guid.Empty,
		HubName = "hub",
		Name = "key",
		KeyPrefix = "prefix",
		Scopes = string.Empty,
		IsActive = true,
		CreatedAt = DateTime.UnixEpoch,
		UpdatedAt = DateTime.UnixEpoch,
	};
}
