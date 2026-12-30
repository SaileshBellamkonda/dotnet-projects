// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <summary>Who can reach the agent's own endpoint (RFC 9987 sections 6 and 10).</summary>
public sealed partial class AgentServerTests
{
	[Fact]
	[Trait("Case", "TC-AGENT-046")]
	[UnsupportedOSPlatform("windows")]
	public async Task UnixSocket_IsReachableByItsOwnerOnly()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no file modes.");
		await using AgentHarness agent = new();
		await using SshUnixAgentListener listener = new();
		Task serving = agent.Agent.ServeAsync(listener, Token);

		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(listener.Address));
		Assert.Equal(
			UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
			File.GetUnixFileMode(Path.GetDirectoryName(listener.Address)!));
		await using AgentWire client = new(await new SshUnixAgentConnector(listener.Address).ConnectAsync(Token));
		Assert.Empty(await ListAsync(client));
		await listener.DisposeAsync();
		await serving;
	}

	[Fact]
	[Trait("Case", "TC-AGENT-047")]
	[SupportedOSPlatform("windows")]
	public async Task NamedPipe_GrantsTheCurrentUserOnly()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Named pipe security is a Windows feature.");
		await using AgentHarness agent = new();
		await using SshNamedPipeAgentListener listener = new();
		Task serving = agent.Agent.ServeAsync(listener, Token);
		await using NamedPipeClientStream pipe = new(".", listener.Address[@"\\.\pipe\".Length..], PipeDirection.InOut, PipeOptions.Asynchronous);
		await pipe.ConnectAsync(Token);

		AuthorizationRuleCollection rules = pipe.GetAccessControl().GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier));

		using WindowsIdentity current = WindowsIdentity.GetCurrent();
		Assert.NotEmpty(rules);
		Assert.All(rules.Cast<PipeAccessRule>(), rule => Assert.Equal(current.User, rule.IdentityReference));
		await listener.DisposeAsync();
		await serving;
	}

	// Someone else's pipe of the name would get the clients, so the name is not shared.
	[Fact]
	[Trait("Case", "TC-AGENT-047")]
	[SupportedOSPlatform("windows")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "No listener is made.")]
	public async Task NamedPipe_OnATakenName_IsNotOpened()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Named pipes are a Windows feature.");
		string name = "goldbull-taken-" + Guid.NewGuid().ToString("N");
		await using NamedPipeServerStream theirs = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

		Assert.Throws<IOException>(() => new SshNamedPipeAgentListener(name));
	}

	// The name of this computer goes the way of the network, as a client on another computer would.
	[Fact]
	[Trait("Case", "TC-AGENT-076")]
	[SupportedOSPlatform("windows")]
	public async Task NamedPipe_RemoteClient_IsRefused()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Named pipes over the network are a Windows feature.");
		await using SshNamedPipeAgentListener listener = new();
		string name = listener.Address[@"\\.\pipe\".Length..];
		string open = "goldbull-open-" + Guid.NewGuid().ToString("N");
		await using NamedPipeServerStream control = new(open, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
		Task waiting = control.WaitForConnectionAsync(Token);

		// The control: the way works on this machine to a pipe that does not reject it.
		await using NamedPipeClientStream reached = new("localhost", open, PipeDirection.InOut, PipeOptions.Asynchronous);
		await reached.ConnectAsync(10000, Token);
		await waiting;

		await using NamedPipeClientStream remote = new("localhost", name, PipeDirection.InOut, PipeOptions.Asynchronous);
		Exception? refused = await Record.ExceptionAsync(() => remote.ConnectAsync(10000, Token));

		Assert.True(refused is IOException or UnauthorizedAccessException, $"A client over the network got: {refused?.ToString() ?? "a connection"}");
	}

	[Fact]
	[Trait("Case", "TC-AGENT-048")]
	[UnsupportedOSPlatform("windows")]
	public void Endpoint_WhoseAccessCannotBeLimited_IsNotOpened()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no file modes.");
		DirectoryInfo parent = Directory.CreateTempSubdirectory("agent");

		try
		{
			Assert.Throws<IOException>(() => new SshUnixAgentListener(parent.FullName, new RefusingAccessControl()));

			Assert.Empty(parent.EnumerateFileSystemInfos());
		}
		finally
		{
			parent.Delete();
		}
	}
}
