// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Agent.Tests;

/// <summary>What agent forwarding takes from the process of an account, which is not trusted.</summary>
/// <remarks>Specification: RFC 9987 section 6.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AgentAccountForwardingTests
{
	private const string NAME = "sshagent0123456789abcdef01234567";

	[Fact]
	[Trait("Case", "TC-ACCOUNTS-143")]
	public async Task Answer_OtherThanAnAgentSocket_IsRefused()
	{
		ServiceCollection services = new();
		services.AddSshServer().ConfigureForwarding(static forwarding => forwarding.AddAgentForwarding("test"));
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISshAccountForwarding forwarding = provider.GetServices<ISshAccountForwarding>().First();
		Assert.True(forwarding.TryRead(default, out SshAccountForwardingRequest? asked));
		string folder = Path.Combine(Path.GetTempPath(), NAME);
		string socket = Path.Combine(folder, "agent.sock");

		Assert.True(asked!.IsAnswer(new SshForwardingEndpoint(socket, 0)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint(socket, 1)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint(string.Empty, 0)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint(Path.Combine(NAME, "agent.sock"), 0)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint(Path.Combine(folder, "other.sock"), 0)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint(Path.Combine(Path.GetTempPath(), "sshagent", "agent.sock"), 0)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint(Path.Combine(folder, "..", NAME, "agent.sock"), 0)));
		Assert.False(asked.IsAnswer(new SshForwardingEndpoint(socket + "\n", 0)));
	}
}
