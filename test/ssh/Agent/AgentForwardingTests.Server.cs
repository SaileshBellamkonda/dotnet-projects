// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

using GoldBull.Ssh.Agent.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Agent;

/// <summary>Agent forwarding as the server does it (RFC 9987 sections 7 and 10).</summary>
public sealed partial class AgentForwardingTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-AGENT-056")]
	public async Task Server_AnnouncesTheStandardNames_OnlyWithForwarding(bool forwarding)
	{
		await using AgentServerHost host = await AgentServerHost.StartAsync(Token, forwarding);
		await using AgentSshClient client = new(host.Connector, forwarding: false);

		ISshConnection connection = await client.ConnectAsync(Token);

		if (forwarding)
		{
			Assert.Equal("0"u8.ToArray(), connection.PeerExtensions["agent-forward"].ToArray());
		}
		else
		{
			Assert.DoesNotContain("agent-forward", connection.PeerExtensions.Keys);
		}
	}

	[Fact]
	[Trait("Case", "TC-AGENT-059")]
	public async Task Server_AcceptsBothSetsOfNames_AndOpensTheMatchingChannels()
	{
		OpenRecorder standard = new(AgentPeerHost.STANDARD_CHANNEL);
		OpenRecorder vendor = new(AgentPeerHost.VENDOR_CHANNEL);
		await using AgentServerHost host = await AgentServerHost.StartAsync(Token);
		await using AgentSshClient client = new(host.Connector, forwarding: false, configure: builder => builder.ConfigureChannels(channels => channels
			.AddChannelHandler(AgentHarness.OWNER, standard)
			.AddChannelHandler(AgentHarness.OWNER, vendor)));
		ISshConnection connection = await client.ConnectAsync(Token);

		string first = await RunWithAgentAsync(host, connection, AgentPeerHost.STANDARD_REQUEST);
		string second = await RunWithAgentAsync(host, connection, AgentPeerHost.VENDOR_REQUEST);
		await using ISshDuplex toFirst = await Connector(first).ConnectAsync(Token);
		await using ISshDuplex toSecond = await Connector(second).ConnectAsync(Token);

		await Waiting.UntilAsync(() => !standard.Opened.IsEmpty && !vendor.Opened.IsEmpty, Token);
		Assert.Single(standard.Opened);
		Assert.Single(vendor.Opened);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-065")]
	public async Task Forwarding_WithoutAPolicy_IsRefused_AndNoEndpointIsMade()
	{
		await using AgentServerHost host = await AgentServerHost.StartAsync(Token, permitted: false);
		await using AgentSshClient client = new(host.Connector, forwarding: false);
		ISshConnection connection = await client.ConnectAsync(Token);
		await using ISshChannel session = await OpenSessionAsync(connection);

		bool accepted = await session.SendRequestAsync(new SshRequest(AgentPeerHost.STANDARD_REQUEST, default, WantReply: true), Token);

		Assert.False(accepted);
		Assert.Equal(0, host.Unused.Calls);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AGENT-059")]
	public async Task Program_IsGivenTheAddressOfItsSessionsForwardedAgent_AndAnotherSessionsNone(bool recorded)
	{
		await using AgentServerHost host = await AgentServerHost.StartAsync(Token, recorded: recorded);
		await using AgentSshClient client = new(host.Connector, forwarding: false);
		ISshConnection connection = await client.ConnectAsync(Token);

		string address = await RunWithAgentAsync(host, connection, AgentPeerHost.STANDARD_REQUEST);
		ISshChannel plain = await OpenSessionAsync(connection);
		Assert.True(await plain.SendRequestAsync(SshSessionRequests.Command("run"), Token));

		AgentServerHost.RunningProgram[] programs = [.. host.Commands.Started];
		Assert.Equal(address, programs[0].Session.Environment["SSH_AUTH_SOCK"]);
		Assert.Equal(address, programs[0].Session.Channel.GetAgentAddress());
		Assert.DoesNotContain("SSH_AUTH_SOCK", programs[1].Session.Environment.Keys);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-059")]
	public async Task EachNamedServerWithForwarding_HasTheSourceOfTheAddress()
	{
		ServiceCollection services = new();

		foreach (string name in (string[])["first", "second"])
		{
			services.AddSshServer(name).ConfigureForwarding(static scope => scope.AddAgentForwarding(AgentHarness.OWNER));
		}

		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetSshHandlers<ISshSessionEnvironmentSource>("first", SshBuilderRole.Server));
		Assert.Single(provider.GetSshHandlers<ISshSessionEnvironmentSource>("second", SshBuilderRole.Server));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-066")]
	public async Task ForwardedEndpoint_IsReachableByTheSessionsAccountOnly()
	{
		await using AgentServerHost host = await AgentServerHost.StartAsync(Token);
		await using AgentSshClient client = new(host.Connector, forwarding: false);
		ISshConnection connection = await client.ConnectAsync(Token);

		string address = await RunWithAgentAsync(host, connection, AgentPeerHost.STANDARD_REQUEST);

		if (OperatingSystem.IsWindows())
		{
			await using NamedPipeClientStream pipe = new(".", address[@"\\.\pipe\".Length..], PipeDirection.InOut, PipeOptions.Asynchronous);
			await pipe.ConnectAsync(Token);
			using WindowsIdentity current = WindowsIdentity.GetCurrent();
			AuthorizationRuleCollection rules = pipe.GetAccessControl().GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));
			Assert.NotEmpty(rules);

			foreach (PipeAccessRule rule in rules)
			{
				Assert.Equal(current.User, rule.IdentityReference);
			}
		}
		else
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(address));
			Assert.Equal(
				UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
				File.GetUnixFileMode(Path.GetDirectoryName(address)!));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-AGENT-067")]
	public async Task ForwardedEndpoint_IsRemovedWithItsSession(bool cut)
	{
		await using AgentServerHost host = await AgentServerHost.StartAsync(Token);
		await using AgentSshClient client = new(host.Connector, forwarding: false);
		ISshConnection connection = await client.ConnectAsync(Token);
		string address = await RunWithAgentAsync(host, connection, AgentPeerHost.STANDARD_REQUEST);
		ISshAgentConnector program = Connector(address);

		if (cut)
		{
			host.Drop();
		}
		else
		{
			Assert.Single(host.Commands.Started).End();
		}

		// A pipe has no entry in the file system, so the wait is on the connection that is refused.
		IOException? refused = null;

		while (refused is null)
		{
			try
			{
				await using ISshDuplex reached = await program.ConnectAsync(Token);
				await Task.Delay(20, Token);
			}
			catch (IOException gone)
			{
				refused = gone;
			}
		}

		Assert.True(OperatingSystem.IsWindows() || !File.Exists(address));
	}

	private static ISshAgentConnector Connector(string address) =>
		OperatingSystem.IsWindows() ? new SshNamedPipeAgentConnector(address) : new SshUnixAgentConnector(address);

	/// <summary>Opens a session, asks for the agent by <paramref name="request"/> and returns where its command reaches it.</summary>
	private async Task<string> RunWithAgentAsync(AgentServerHost host, ISshConnection connection, string request)
	{
		int running = host.Commands.Started.Count;
		ISshChannel session = await OpenSessionAsync(connection);
		Assert.True(await session.SendRequestAsync(new SshRequest(request, default, WantReply: true), Token));
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("run"), Token));
		string? address = host.Commands.Started.ElementAt(running).Session.Channel.GetAgentAddress();
		Assert.NotNull(address);

		return address;
	}

	/// <summary>Accepts channels of one type and records them.</summary>
	private sealed class OpenRecorder(string channelType) : ISshChannelHandler
	{
		public string ChannelType => channelType;

		public ConcurrentQueue<ISshChannel> Opened { get; } = new();

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			Opened.Enqueue(await request.AcceptAsync(cancellationToken: cancellationToken));
	}
}
