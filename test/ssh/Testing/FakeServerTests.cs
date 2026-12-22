// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Text;

using GoldBull.Ssh.Testing.Doubles;

namespace GoldBull.Ssh.Testing;

/// <summary>The scripted server, and what the testing package as a whole must not do.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class FakeServerTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public FakeServerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-KIT-009")]
	public async Task ScriptedCommand_IsAnswered_AndReported()
	{
		await using SshFakeServer server = await StartAsync();
		await using KitClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);

		(string output, uint? status) = await client.RunAsync(connection, "uptime", Token);

		Assert.Equal(("up 1 day\n", 0u), (output, status));
		Assert.Equal(new SshFakeCommand { UserName = KitClient.USER, Command = "uptime", Expected = true }, Assert.Single(server.Commands));
		Assert.Contains(new SshFakeAuthentication { UserName = KitClient.USER, Method = "password", Accepted = true }, server.Authentications);
	}

	[Fact]
	[Trait("Case", "TC-KIT-010")]
	public async Task UnscriptedCommand_IsRefused_AndRecorded()
	{
		await using SshFakeServer server = await StartAsync();
		await using KitClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);

		Exception? refused = await Record.ExceptionAsync(() => client.StartAsync(connection, "reboot", Token));

		Assert.IsType<SshException>(refused);

		// A channel request returns false on SSH_MSG_CHANNEL_FAILURE only; a channel that closes instead throws.
		await using ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: Token);
		byte[] command = new PeerDataWriter().WriteString("reboot").ToArray();
		Assert.False(await channel.SendRequestAsync(new SshRequest("exec", command, WantReply: true), Token));

		SshFakeCommand unexpected = new() { UserName = KitClient.USER, Command = "reboot", Expected = false };
		Assert.Equal([unexpected, unexpected], server.Commands);
		Assert.False(connection.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-KIT-012")]
	public async Task NoMember_ListensOnOrConnectsToAnAddress()
	{
		await using SshFakeServer server = await StartAsync();
		Assembly package = typeof(SshFakeServer).Assembly;

		IEnumerable<ParameterInfo> parameters = package.GetExportedTypes()
			.SelectMany(static type => type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
			.OfType<MethodBase>()
			.Where(static method => !(method.Name == nameof(ISshCarrierConnector.ConnectAsync) && typeof(ISshCarrierConnector).IsAssignableFrom(method.DeclaringType)))
			.SelectMany(static method => method.GetParameters());

		Assert.DoesNotContain(parameters, static parameter =>
			typeof(EndPoint).IsAssignableFrom(parameter.ParameterType)
			|| parameter.ParameterType == typeof(IPAddress)
			|| parameter.ParameterType == typeof(Uri)
			|| string.Equals(parameter.Name, "port", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(package.GetReferencedAssemblies(), static reference => reference.Name is "System.Net.Sockets" or "System.Net.Quic");
	}

	[Fact]
	[Trait("Case", "TC-KIT-013")]
	public async Task HostKeys_AreGenerated_AndNoneIsStoredOrWritten()
	{
		await using SshFakeServer first = await StartAsync();
		await using SshFakeServer second = await StartAsync();
		string path = typeof(SshFakeServer).Assembly.Location;

		byte[] image = await File.ReadAllBytesAsync(path, Token);
		using PEReader portable = new(File.OpenRead(path));
		MetadataReader metadata = portable.GetMetadataReader();
		List<string> types = [.. metadata.TypeReferences
			.Select(metadata.GetTypeReference)
			.Select(type => $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}")];

		Assert.NotEqual(first.HostKey.Blob.ToArray(), second.HostKey.Blob.ToArray());
		Assert.Empty(typeof(SshFakeServer).Assembly.GetManifestResourceNames());
		Assert.Equal(-1, image.AsSpan().IndexOf("PRIVATE KEY"u8));
		Assert.Equal(-1, image.AsSpan().IndexOf(Encoding.Unicode.GetBytes("PRIVATE KEY")));
		Assert.NotEmpty(types);
		Assert.Empty(types.Intersect(["System.IO.File", "System.IO.FileStream", "System.IO.Directory", "System.IO.FileInfo"], StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-KIT-014")]
	public async Task Package_UsesPublicContractsOnly()
	{
		await using SshFakeServer server = await StartAsync();
		Assembly package = typeof(SshFakeServer).Assembly;

		List<AssemblyName> references = [.. package.GetReferencedAssemblies().Where(static name => name.Name!.StartsWith("GoldBull.", StringComparison.Ordinal))];

		Assert.NotEmpty(references);
		Assert.DoesNotContain(references, static name => name.Name!.EndsWith(".TestKit", StringComparison.Ordinal));
		Assert.All(references, name => Assert.DoesNotContain(
			Assembly.Load(name).GetCustomAttributes<InternalsVisibleToAttribute>(),
			friend => friend.AssemblyName.StartsWith(package.GetName().Name!, StringComparison.Ordinal)));
	}

	[Fact]
	[Trait("Case", "TC-KIT-015")]
	public async Task HostKeyNobodyTrusted_IsRefused()
	{
		await using SshFakeServer server = await StartAsync();
		await using KitClient client = new(server.Connector);

		await Assert.ThrowsAsync<SshHostKeyException>(() => client.ConnectAsync(hostKey: null, Token));

		Assert.Empty(server.Authentications);
	}

	[Fact]
	[Trait("Case", "TC-KIT-016")]
	public async Task Disposal_EndsEveryPendingCall()
	{
		SshFakeServer server = await StartAsync();
		server.HoldCommand("sleep");
		await using KitClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(server.HostKey, Token);
		ISshRemoteProgram program = await client.StartAsync(connection, "sleep", Token);
		SshFakeClient raw = await SshFakeClient.ConnectAsync(
			await server.Connector.ConnectAsync(new DnsEndPoint("server.example.test", 22), Token),
			Token);
		Task<SshMessage> waiting = raw.ReceiveAsync(Token).AsTask();
		Task<SshSessionExit> running = program.Completion;

		await raw.DisposeAsync();
		Exception? ofRaw = await Record.ExceptionAsync(() => waiting.WaitAsync(Token));
		await server.DisposeAsync();
		Exception? ofProgram = await Record.ExceptionAsync(() => running.WaitAsync(Token));

		Assert.IsType<ObjectDisposedException>(ofRaw);
		Assert.IsType<SshDisconnectedException>(ofProgram);
		await connection.Closed.WaitAsync(Token);
	}

	public void Dispose() => _timeout.Dispose();

	/// <summary>A server told to accept the test's user and to answer <c>uptime</c>.</summary>
	private async Task<SshFakeServer> StartAsync()
	{
		SshFakeServer server = await SshFakeServer.StartAsync(cancellationToken: Token);
		server.AcceptPassword(KitClient.USER, KitClient.PASSWORD).AnswerCommand("uptime", "up 1 day\n");

		return server;
	}
}
