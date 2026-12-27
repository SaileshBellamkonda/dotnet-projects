// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.FrontEnd;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>The address a front end reports is recorded as reported and decides nothing.</summary>
/// <remarks>
/// <para>The front end and the server share the test process here, each with its side of the feed.</para>
/// <para>Specification: none (GoldBull design); unix(7).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrontEndAddressTests : IDisposable
{
	private static readonly IPEndPoint Claimed = new(IPAddress.Parse("203.0.113.7"), 4711);

	private readonly string _folder = Path.Combine(Path.GetTempPath(), "gbf-" + Guid.NewGuid().ToString("N")[..8]);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private string Feed => Path.Combine(_folder, "feed");

	/// <inheritdoc />
	public void Dispose()
	{
		if (Directory.Exists(_folder))
		{
			Directory.Delete(_folder, recursive: true);
		}
	}

	/// <summary>TC-FRONTEND-007: a login over the feed works, and the audit marks the address as reported.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-007")]
	public async Task Feed_Login_RecordsTheAddressAsReported()
	{
		if (!CanRun())
		{
			Assert.Skip("Linux without root.");
			return;
		}

		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		AuditRecorder audit = new();
		await using ServerHost host = Server(new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey), audit);
		await host.StartServicesAsync(Token);
		await using QueueListener web = new();
		Task relaying = Task.Run(() => RelayAsync(web), Token);
		await using (StoreClient client = FrontEndHarness.Client(web, host.HostKey))
		{
			await using ISshConnection connection = await client.ConnectAsync(FrontEndHarness.USER, FrontEndHarness.Credentials(userKey), Token);
			Assert.Equal(FrontEndHarness.COMMAND, await FrontEndHarness.RunAsync(connection, Token));
		}

		await relaying.WaitAsync(TimeSpan.FromSeconds(30), Token);
		SshAuditEvent reported = Assert.Single(audit.Events, static entry => entry.Properties.ContainsKey("reported.remoteAddress"));
		Assert.Equal("203.0.113.7", reported.Properties["reported.remoteAddress"]);
		Assert.Equal("4711", reported.Properties["reported.remotePort"]);
		Assert.Equal("true", reported.Properties["reported"]);
		Assert.All(audit.Events, static entry => Assert.Null(entry.RemoteEndPoint));
		Assert.Contains(audit.Events, static entry => entry.Action == "front-end" && entry.Properties.ContainsKey("frontEndUserId"));
	}

	/// <summary>TC-FRONTEND-008: the reported address does not satisfy a key that is restricted to it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-008")]
	public async Task Feed_KeyRestrictedToTheClaimedAddress_IsRefused()
	{
		if (!CanRun())
		{
			Assert.Skip("Linux without root.");
			return;
		}

		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		SshAuthorizedKey restricted = new() { Key = userKey.PublicKey, Options = [new SshAuthorizedKeyOption("from", "203.0.113.7", IsCritical: true)] };
		await using ServerHost host = Server(new SingleKey(FrontEndHarness.USER, restricted), new AuditRecorder());
		await host.StartServicesAsync(Token);
		await using QueueListener web = new();
		Task relaying = Task.Run(() => RelayAsync(web), Token);
		await using (StoreClient client = FrontEndHarness.Client(web, host.HostKey))
		{
			_ = await Assert.ThrowsAnyAsync<SshException>(
				async () => await client.ConnectAsync(FrontEndHarness.USER, FrontEndHarness.Credentials(userKey), Token));
		}

		await relaying.WaitAsync(TimeSpan.FromSeconds(30), Token);
	}

	/// <summary>TC-FRONTEND-009: a feed connection over the limit of the front end is closed.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-009")]
	public async Task Feed_OverItsLimit_ClosesTheConnection()
	{
		if (!CanRun())
		{
			Assert.Skip("Linux without root.");
			return;
		}

		await using ServerHost host = Server(new MemoryKeyStore(), new AuditRecorder(), maximum: 1);
		await host.StartServicesAsync(Token);
		using System.Net.Sockets.Socket first = await ConnectAsync();
		using System.Net.Sockets.Socket second = await ConnectAsync();

		Assert.Equal(0, await second.ReceiveAsync(new byte[1], Token).AsTask().WaitAsync(TimeSpan.FromSeconds(30), Token));
	}

	/// <summary>TC-FRONTEND-010: the header gives the address back and takes not one byte more.</summary>
	/// <param name="address">The address, or empty for none.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("")]
	[InlineData("203.0.113.7")]
	[InlineData("2001:db8::7")]
	[Trait("Case", "TC-FRONTEND-010")]
	public async Task Header_IsReadExactly(string address)
	{
		ArgumentNullException.ThrowIfNull(address);
		IPEndPoint? claimed = address.Length == 0 ? null : new IPEndPoint(IPAddress.Parse(address), 4711);
		using MemoryStream stream = new();
		await SshFrontEndHeader.WriteAsync(stream, claimed, Token);
		stream.WriteByte(42);
		stream.Position = 0;

		Assert.Equal(claimed, await SshFrontEndHeader.ReadAsync(stream, Token));
		Assert.Equal(42, stream.ReadByte());
	}

	/// <summary>TC-FRONTEND-011: bytes that are no header are refused.</summary>
	/// <param name="bytes">What arrives, as hexadecimal text.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData("5353482D322E3000")]
	[InlineData("5353484602000000")]
	[InlineData("5353484601050000")]
	[Trait("Case", "TC-FRONTEND-011")]
	public async Task Header_ThatIsNone_IsRefused(string bytes)
	{
		using MemoryStream stream = new(Convert.FromHexString(bytes));

		_ = await Assert.ThrowsAsync<InvalidDataException>(async () => await SshFrontEndHeader.ReadAsync(stream, Token));
	}

	/// <summary>TC-FRONTEND-016: while a network is denied, a client of unknown address is refused.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-016")]
	public async Task Feed_WithADeniedNetwork_IsRefused()
	{
		if (!CanRun())
		{
			Assert.Skip("Linux without root.");
			return;
		}

		using SshEcdsaPrivateKey userKey = FrontEndHarness.UserKey();
		await using ServerHost host = Server(new MemoryKeyStore().With(FrontEndHarness.USER, userKey.PublicKey), new AuditRecorder(), denied: "198.51.100.0/24");
		await host.StartServicesAsync(Token);
		await using QueueListener web = new();
		Task relaying = Task.Run(() => RelayAsync(web), Token);
		await using (StoreClient client = FrontEndHarness.Client(web, host.HostKey))
		{
			_ = await Assert.ThrowsAnyAsync<SshException>(
				async () => await client.ConnectAsync(FrontEndHarness.USER, FrontEndHarness.Credentials(userKey), Token));
		}

		await relaying.WaitAsync(TimeSpan.FromSeconds(30), Token);
	}

	/// <summary>TC-FRONTEND-018: a relay ends once the server has closed, also for a client that takes no more.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-FRONTEND-018")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The relay disposes its carrier.")]
	public async Task Relay_ClientThatStopsReading_EndsAfterTheServerClosed()
	{
		if (!CanRun())
		{
			Assert.Skip("Linux without root.");
			return;
		}

		_ = Directory.CreateDirectory(_folder);
		using System.Net.Sockets.Socket server = new(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
		server.Bind(new System.Net.Sockets.UnixDomainSocketEndPoint(Feed));
		server.Listen();
		SshFrontEndRelay relay = new(new SshFrontEndRelayOptions { SocketPath = Feed, ServerUserId = UserId() });
		Task relaying = relay.RelayAsync(new StalledCarrier(), Token);

		using (System.Net.Sockets.Socket accepted = await server.AcceptAsync(Token))
		{
			_ = await accepted.SendAsync(new byte[1024], Token);
		}

		await relaying.WaitAsync(TimeSpan.FromSeconds(60), Token);
	}

	private static bool CanRun() => OperatingSystem.IsLinux() && !Environment.IsPrivilegedProcess;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The relay disposes its carrier.")]
	private async Task RelayAsync(QueueListener web)
	{
		SshFrontEndRelay relay = new(new SshFrontEndRelayOptions { SocketPath = Feed, ServerUserId = UserId() });
		await relay.RelayAsync(new ClaimingCarrier(await web.AcceptAsync(Token), Claimed), Token);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller disposes it.")]
	private async Task<System.Net.Sockets.Socket> ConnectAsync()
	{
		System.Net.Sockets.Socket socket = new(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
		await socket.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(Feed), Token);

		return socket;
	}

	private static uint UserId()
	{
		string line = File.ReadLines("/proc/self/status").First(static text => text.StartsWith("Uid:", StringComparison.Ordinal));

		return uint.Parse(line.Split('\t', StringSplitOptions.RemoveEmptyEntries)[2], System.Globalization.CultureInfo.InvariantCulture);
	}

	private ServerHost Server(ISshAuthorizedKeyStore keys, AuditRecorder audit, int maximum = 8, string? denied = null)
	{
		if (!OperatingSystem.IsLinux())
		{
			throw new PlatformNotSupportedException();
		}

		_ = Directory.CreateDirectory(_folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		SshFrontEndFeedOptions options = new() { SocketPath = Feed, FrontEndAccount = Environment.UserName, MaximumConnections = maximum };

		return new ServerHost(builder =>
		{
			FrontEndHarness.Separate(builder.WithKeys(keys));
			builder.Services.AddSingleton<ISshAuditSink>(audit);
			builder.UseListener(ServerHost.OWNER, new SshFrontEndFeedListenerFactory(options));

			if (denied is not null)
			{
				builder.Services.Configure<SshServerDefenceOptions>(defence => defence.DeniedNetworks.Add(denied));
			}
		});
	}

	// A client that neither takes what is written to it nor sends anything.
	private sealed class StalledCarrier : ISshCarrier
	{
		public Stream Stream { get; } = new StalledStream();

		public EndPoint? RemoteEndPoint => null;

		public EndPoint? LocalEndPoint => null;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask DisposeAsync() => Stream.DisposeAsync();
	}

	private sealed class StalledStream : MemoryStream
	{
		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken);

			return 0;
		}

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			await Task.Delay(Timeout.Infinite, cancellationToken);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) =>
			Task.Delay(Timeout.Infinite, cancellationToken);
	}

	private sealed class SingleKey(string user, SshAuthorizedKey key) : ISshAuthorizedKeyStore
	{
		public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<SshAuthorizedKey>>(userName == user ? [key] : []);

		public ValueTask AddAsync(string userName, SshAuthorizedKey added, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();

		public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException();
	}
}
