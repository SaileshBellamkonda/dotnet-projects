// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.Versioning;

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <content>The connectors against an endpoint of this process (RFC 9987 section 6).</content>
public sealed partial class AgentClientTests
{
	// The socket belongs to the user the tests run as. A socket of another user cannot be made without a second account,
	// so the refusal of one has no test.
	[Fact]
	[Trait("Case", "TC-AGENT-046")]
	[UnsupportedOSPlatform("windows")]
	public async Task UnixConnector_ReachesASocketOfTheCurrentUser()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The pipe connector serves Windows.");
		using SocketDirectory directory = new();
		using Socket listener = directory.Listen();
		await using SshAgentClient client = new(new SshUnixAgentConnector(directory.Path));

		Task<IReadOnlyList<SshAgentIdentity>> listing = client.GetIdentitiesAsync(Token).AsTask();
		using Socket accepted = await listener.AcceptAsync(Token);
		await accepted.ReceiveAsync(new byte[5], Token);
		await accepted.SendAsync(FakeAgent.Identities(Blob(1)), Token);

		Assert.Single(await listing);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-046")]
	[UnsupportedOSPlatform("windows")]
	public async Task UnixConnector_SaysALostConnectionAsAStreamDoes()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The pipe connector serves Windows.");
		using SocketDirectory directory = new();
		using Socket listener = directory.Listen();
		SshUnixAgentConnector connector = new(directory.Path);

		await using (ISshDuplex ended = await connector.ConnectAsync(Token))
		{
			using Socket accepted = await listener.AcceptAsync(Token);
			await ended.CompleteWritesAsync(Token);
			Assert.Equal(0, await accepted.ReceiveAsync(new byte[1], Token));
		}

		ISshDuplex connection = await connector.ConnectAsync(Token);
		(await listener.AcceptAsync(Token)).Dispose();

		Assert.Equal(0, await connection.Stream.ReadAsync(new byte[1], Token));
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await connection.Stream.WriteAsync(new byte[1], Token));
		await connection.DisposeAsync();
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => _ = await connection.Stream.ReadAsync(new byte[1], Token));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-046")]
	[UnsupportedOSPlatform("windows")]
	public async Task UnixConnector_WithNothingListening_IsUnavailable()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The pipe connector serves Windows.");
		using SocketDirectory directory = new();
		await using SshAgentClient client = new(new SshUnixAgentConnector(directory.Path));

		await AssertFailureAsync(SshKeyFailure.DeviceUnavailable, () => client.GetIdentitiesAsync(Token).AsTask());
		Assert.Throws<ArgumentException>(() => new SshUnixAgentConnector(string.Empty));
	}

	// Only a pipe of this machine: a pipe of a server elsewhere would send the requests over the network.
	[Fact]
	[Trait("Case", "TC-AGENT-047")]
	[SupportedOSPlatform("windows")]
	public void PipeConnector_TakesALocalPipeOnly()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Named pipes are a Windows feature.");

		foreach (string path in new[] { @"\\server\pipe\agent", @"C:\temp\agent", @"\\.\pipe\", @"\\.\pipe\a\b", "agent" })
		{
			Assert.Throws<ArgumentException>(() => new SshNamedPipeAgentConnector(path));
		}
	}

	[Fact]
	[Trait("Case", "TC-AGENT-047")]
	[SupportedOSPlatform("windows")]
	public async Task PipeConnector_ReachesAPipeOfTheCurrentUser()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Named pipes are a Windows feature.");
		string name = $"goldbull-{Guid.NewGuid():N}";
		await using NamedPipeServerStream server = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
		await using SshAgentClient client = new(new SshNamedPipeAgentConnector($@"\\.\pipe\{name}"));

		Task<IReadOnlyList<SshAgentIdentity>> listing = client.GetIdentitiesAsync(Token).AsTask();
		await server.WaitForConnectionAsync(Token);
		await server.ReadExactlyAsync(new byte[5], Token);
		await server.WriteAsync(FakeAgent.Identities(Blob(1)), Token);

		Assert.Single(await listing);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-047")]
	[SupportedOSPlatform("windows")]
	public async Task PipeConnector_SaysALostConnectionAsAStreamDoes()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Named pipes are a Windows feature.");
		string name = $"goldbull-{Guid.NewGuid():N}";
		NamedPipeServerStream server = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
		ISshDuplex connection;

		await using (server)
		{
			Task waiting = server.WaitForConnectionAsync(Token);
			connection = await new SshNamedPipeAgentConnector($@"\\.\pipe\{name}").ConnectAsync(Token);
			await waiting;
		}

		Assert.Equal(0, await connection.Stream.ReadAsync(new byte[1], Token));
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await connection.Stream.WriteAsync(new byte[1], Token));
		await connection.DisposeAsync();
		await Assert.ThrowsAsync<ObjectDisposedException>(async () => _ = await connection.Stream.ReadAsync(new byte[1], Token));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-047")]
	[SupportedOSPlatform("windows")]
	public async Task PipeConnector_WithNothingListening_IsUnavailable()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Named pipes are a Windows feature.");
		await using SshAgentClient client = new(new SshNamedPipeAgentConnector($@"\\.\pipe\goldbull-{Guid.NewGuid():N}"));

		await AssertFailureAsync(SshKeyFailure.DeviceUnavailable, () => client.GetIdentitiesAsync(Token).AsTask());
	}

	/// <summary>A directory of its own for one socket.</summary>
	private sealed class SocketDirectory : IDisposable
	{
		private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("agent");

		public string Path => System.IO.Path.Combine(_directory.FullName, "socket");

		public Socket Listen()
		{
			Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
			listener.Bind(new UnixDomainSocketEndPoint(Path));
			listener.Listen(1);

			return listener;
		}

		public void Dispose() => _directory.Delete(recursive: true);
	}
}
