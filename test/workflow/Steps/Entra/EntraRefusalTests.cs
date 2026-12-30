// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>Everything that is refused is refused before Microsoft Graph is called.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntraRefusalTests
{
	private static async Task<string> RefusedAsync(EntraStepsHost host, Func<Task> run)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(run).ConfigureAwait(true);
		Assert.Empty(host.Graph.Requests);
		return failure.Message;
	}

	[Theory]
	[InlineData("ann@evil.com")]
	[InlineData("ann@sub.example.com")]
	[InlineData("ann@example.com.evil.com")]
	[InlineData("ann@evil.com@example.com")]
	[InlineData("ann@exаmple.com")]
	public async Task ANameOfAnotherDomain_IsRefused(string upn)
	{
		using EntraStepsHost host = new();

		_ = await RefusedAsync(host, () => host.GetAsync(upn));
		_ = await RefusedAsync(host, () => host.CreateAsync(upn));
		_ = await RefusedAsync(host, () => host.EnableAsync(false, upn));
	}

	[Theory]
	[InlineData("")]
	[InlineData("ann")]
	[InlineData("../groups")]
	[InlineData("a/b@example.com")]
	[InlineData("a?$filter=x@example.com")]
	[InlineData("$ann@example.com")]
	[InlineData("11111111-2222-3333-4444-555555555555/memberOf")]
	public async Task AUserThatIsNoIdAndNoName_IsRefused(string user)
	{
		using EntraStepsHost host = new();

		_ = await RefusedAsync(host, () => host.GetAsync(user));
	}

	[Fact]
	public async Task NothingIsAllowedByDefault()
	{
		using EntraStepsHost host = new(static options => options.AllowedUserDomains.Clear());

		Assert.Contains("AllowedUserDomains", await RefusedAsync(host, () => host.GetAsync()), StringComparison.Ordinal);
		_ = await RefusedAsync(host, () => host.FindAsync("a"));
		_ = await RefusedAsync(host, () => host.RevokeAsync(EntraStepsHost.ID));
	}

	[Theory]
	[InlineData("CreateUser")]
	[InlineData("UpdateUser")]
	[InlineData("SetAccountEnabled")]
	[InlineData("AddGroupMember")]
	[InlineData("RemoveGroupMember")]
	[InlineData("RevokeSignInSessions")]
	public async Task AWriteThatIsNotEnabled_IsRefused(string step)
	{
		using EntraStepsHost host = new(static options => options.AllowedWriteOperations.Clear());

		Assert.Contains("AllowedWriteOperations", await RefusedAsync(host, () => step switch
		{
			"CreateUser" => host.CreateAsync(),
			"UpdateUser" => host.UpdateAsync(EntraStepsHost.UPN, ("department", "x")),
			"SetAccountEnabled" => host.EnableAsync(false),
			"AddGroupMember" => host.AddAsync(),
			"RemoveGroupMember" => host.RemoveAsync(),
			_ => host.RevokeAsync(),
		}), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("66666666-7777-8888-9999-000000000001")]
	[InlineData("66666666-7777-8888-9999-000000000000/members")]
	[InlineData("staff")]
	public async Task AGroupThatIsNotListed_IsRefused(string group)
	{
		using EntraStepsHost host = new();

		_ = await RefusedAsync(host, () => host.AddAsync(group));
		_ = await RefusedAsync(host, () => host.RemoveAsync(group));
	}

	[Theory]
	[InlineData("passwordProfile")]
	[InlineData("PasswordProfile")]
	[InlineData("userPrincipalName")]
	[InlineData("accountEnabled")]
	[InlineData("passwordPolicies")]
	[InlineData("identities")]
	[InlineData("userType")]
	[InlineData("id")]
	public async Task APropertyThatIsNeverWritten_IsRefused_WhateverTheListSays(string property)
	{
		using EntraStepsHost host = new(options => options.WritableProperties.Add(property));

		_ = await RefusedAsync(host, () => host.UpdateAsync(EntraStepsHost.UPN, (property, "x")));
		_ = await RefusedAsync(host, () => host.CreateAsync(EntraStepsHost.UPN, (property, "x")));
	}

	[Theory]
	[InlineData("jobTitle")]
	[InlineData("@odata.type")]
	public async Task APropertyThatIsNotListed_IsRefused(string property)
	{
		using EntraStepsHost host = new();

		_ = await RefusedAsync(host, () => host.UpdateAsync(EntraStepsHost.UPN, (property, "x")));
	}

	[Fact]
	public async Task AnObjectAsAValue_IsRefused()
	{
		using EntraStepsHost host = new();

		_ = await RefusedAsync(host, () => host.UpdateAsync(EntraStepsHost.UPN, ("department", new { nested = 1 })));
	}

	[Theory]
	[InlineData("web")]
	[InlineData("missing")]
	public async Task AConnectionOfAnotherType_IsRefused(string connection)
	{
		using EntraStepsHost host = new();

		_ = await RefusedAsync(host, () => host.GetAsync(connection: connection));
	}
}
