// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Carriers.CallHome.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>Both libraries over TCP, and what the listener keeps while nobody takes its results.</summary>
public sealed partial class CallHomeTests
{
	[Fact]
	[Trait("Case", "TC-CALLHOME-001")]
	public async Task ServerLibraryCallingOverTcp_IsServedByTheClientLibrary()
	{
		await using DeviceServer device = new();
		await device.StartAsync(Token);
		ServiceCollection services = new();
		services.AddSshClient();
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshCallHomeListenerOptions listening = new();
		listening.Servers.Add(Registration.Of("device-1", DeviceServer.PASSWORD, new PinnedKey(device.HostKey, "device-1")));
		await using SshCallHomeListener listener = new(
			listening,
			provider.GetRequiredService<ISshCarrierClient>(),
			new SshCallHomeTcpCarrierListener(new IPEndPoint(IPAddress.Loopback, 0)));
		await listener.StartAsync(Token);
		SshCallHomeCallerOptions calling = new() { Host = "127.0.0.1", Port = Assert.IsType<IPEndPoint>(listener.LocalEndPoint).Port };
		await using SshCallHomeCaller caller = new(calling, device.CarrierServer.ServeAsync);
		await caller.StartAsync(Token);

		SshCallHomeConnection accepted = await listener.AcceptAsync(Token);

		Assert.Equal("device-1", accepted.Server.HostName);
		Assert.False(accepted.Connection.IsServer);
		SshRequestReply reply = await accepted.Connection.SendGlobalRequestAsync(new SshRequest($"unknown@{SshPrivateNames.DOMAIN}", default, WantReply: true), Token);
		Assert.False(reply.Succeeded);
		await caller.StopAsync(Token);
		await accepted.Connection.Closed.WaitAsync(Token);
		await accepted.Connection.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-012")]
	public async Task ResultsThatNobodyTakes_KeepTheirCallersPending()
	{
		await using PeerSshServer server = new();
		SshCallHomeListenerOptions options = new() { TimeProvider = _time, MaximumPendingCallers = 2 };
		options.Servers.Add(Registration.Of(server, "device-1"));
		await using CallHomeHost host = new(options);
		await host.Listener.StartAsync(Token);

		// Two results wait to be taken and two callers wait for room among them.
		for (byte index = 1; index <= 4; index++)
		{
			await CallUntilLetInAsync(host, server, new IPAddress([10, 0, 1, index]));
		}

		Assert.Empty(await ReadToCloseAsync(host.Source.Dial(Elsewhere)));

		for (int index = 0; index < 4; index++)
		{
			SshCallHomeConnection accepted = await host.Listener.AcceptAsync(Token);
			await accepted.Connection.DisposeAsync();
		}
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-021")]
	public async Task DisposedListener_ClosesTheConnectionsNobodyTook()
	{
		await using PeerSshServer server = new();
		await using CallHomeHost host = await StartHostAsync(Registration.Of(server, "device-1"));
		SshConnection served = await server.AcceptAsync(host.Source.Dial(Home), Token);

		await host.Listener.DisposeAsync();

		await served.Closed.WaitAsync(Token);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => host.Listener.AcceptAsync(Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-005")]
	public async Task VerifierThatFails_IsReported_AndNothingIsOffered()
	{
		await using PeerSshServer server = new();
		await using CallHomeHost host = await StartHostAsync(Registration.Of("device-1", server.AcceptedPassword, new Failing()));
		Task<SshConnection> serving = server.AcceptAsync(host.Source.Dial(Home), Token);

		SshException failure = await Assert.ThrowsAnyAsync<SshException>(() => host.Listener.AcceptAsync(Token).AsTask());

		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, failure.DisconnectReason);
		await Assert.ThrowsAnyAsync<SshException>(() => serving);
		Assert.Empty(server.Passwords);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-021")]
	public async Task LostCarrierListener_EndsTheWaitForCallers()
	{
		await using CallHomeHost host = await StartHostAsync();
		Task waiting = host.Listener.AcceptAsync(Token).AsTask();

		await host.Source.DisposeAsync();

		await Assert.ThrowsAsync<SshException>(() => waiting);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-CALLHOME-009")]
	public async Task RegistrationWithoutItsOwnTrustAndCredentials_IsRefused(bool withoutTrust)
	{
		await using PeerSshServer server = new();
		SshConnectionIdentity entry = Registration.Of(server, "device-1");
		SshCallHomeListenerOptions options = new();
		options.Servers.Add(withoutTrust ? entry with { HostTrust = null } : entry with { Credentials = null });

		Assert.Throws<ArgumentException>(() => new CallHomeHost(options));
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-013")]
	public async Task AuthenticationThatStalls_IsAbandonedAfterItsTimeLimit()
	{
		await using PeerSshServer server = new();
		StalledMethod method = new();
		SshConnectionIdentity entry = Registration.Of(server, "device-1") with { Credentials = new SshCredentialSet { Methods = [method] } };
		await using CallHomeHost host = await StartHostAsync(entry);
		Task<SshConnection> serving = server.AcceptAsync(host.Source.Dial(Home), Token);
		Task<SshCallHomeConnection> accepting = host.Listener.AcceptAsync(Token).AsTask();
		await method.Started.Task.WaitAsync(Token);

		_time.Advance(TimeSpan.FromSeconds(59));
		Assert.NotSame(accepting, await Task.WhenAny(accepting, Task.Delay(TimeSpan.FromMilliseconds(200), Token)));
		_time.Advance(TimeSpan.FromSeconds(1));

		await Assert.ThrowsAsync<SshDisconnectedException>(() => accepting);
		await Assert.ThrowsAnyAsync<Exception>(() => serving);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-015")]
	public async Task AddressesOfOneIpv6Prefix_AreOneSource()
	{
		await using CallHomeHost host = await StartHostAsync();
		Task<byte[]>[] callers = [.. Enumerable.Range(1, 10).Select(index => ReadToCloseAsync(host.Source.Dial(IPAddress.Parse($"2001:db8:0:1::{index:x}"))))];
		Task<byte[]> neighbour = ReadToCloseAsync(host.Source.Dial(IPAddress.Parse("2001:db8:0:2::1")));

		await ReadToCloseAsync(host.Source.Dial(IPAddress.Parse("2001:db8:0:1:ffff::1")));

		Assert.All(callers, static caller => Assert.False(caller.IsCompleted));
		Assert.False(neighbour.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-015")]
	public async Task CallersWithoutAnAddress_ShareOneSource()
	{
		await using CallHomeHost host = await StartHostAsync();
		Task<byte[]>[] callers = [.. Enumerable.Range(0, 10).Select(_ => ReadToCloseAsync(DialWithoutAddress(host)))];

		await ReadToCloseAsync(DialWithoutAddress(host));

		Assert.All(callers, static caller => Assert.False(caller.IsCompleted));
	}

	private static InMemoryCarrier DialWithoutAddress(CallHomeHost host)
	{
		(InMemoryCarrier caller, InMemoryCarrier accepted) = InMemoryCarrier.CreatePair();
		host.Source.Feed(accepted);

		return caller;
	}

	// A method that waits for something that never comes, and does not watch its token.
	private sealed class StalledMethod : ISshClientAuthenticationMethod
	{
		public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Name => "password";

		public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
		{
			Started.TrySetResult();
			await new TaskCompletionSource().Task;
		}
	}

	private sealed class Failing : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			throw new IOException("The store cannot be read.");
	}

	// The place of the call before is given back just after its server has seen the success.
	private async Task CallUntilLetInAsync(CallHomeHost host, PeerSshServer server, IPAddress from)
	{
		while (true)
		{
			try
			{
				_ = await server.AcceptAsync(host.Source.Dial(from), Token);

				return;
			}
			catch (SshException)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
				_time.Advance(TimeSpan.FromSeconds(1));
			}
		}
	}
}
