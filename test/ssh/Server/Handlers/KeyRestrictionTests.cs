// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>What the attributes of an authorized key keep its holder from, whatever handlers the server has.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 sections 3.1 and 4.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KeyRestrictionTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly TestKey _key = TestKey.Ecdsa();
	private readonly SessionHandlers _handlers = new();

	public KeyRestrictionTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_key.Dispose();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task ForcedCommand_RunsInPlaceOfWhatShellAndExecAsk()
	{
		await using ServerHost host = await StartAsync([Option("command-override", "backup")]);
		await using ClientPeer client = await LoginAsync(host);

		Assert.True(await AskAsync(client, SshSessionRequests.Command("rm -rf /")));
		Assert.True(await AskAsync(client, SshSessionRequests.Shell()));

		Assert.Equal(["backup", "backup"], _handlers.Started.Select(static program => program.Command));
	}

	// Whoever may set the command of a key must not get by it what the policy refuses, nor lose a refusal of what it asks.
	[Theory]
	[InlineData("command backup", false, false, false)]
	[InlineData("request shell", true, false, true)]
	[InlineData("command listing", true, true, false)]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task ForcedCommand_IsAllowedOnlyWithWhatIsAsked(string refused, bool exec, bool shell, bool listing)
	{
		await using ServerHost host = await StartAsync(
			[Option("command-override", "backup")],
			allows: request => $"command {request.Target}" != refused && $"request {request.RequestName}" != refused);
		await using ClientPeer client = await LoginAsync(host);

		Assert.Equal(exec, await AskAsync(client, SshSessionRequests.Command("backup")));
		Assert.Equal(shell, await AskAsync(client, SshSessionRequests.Shell()));
		Assert.Equal(listing, await AskAsync(client, SshSessionRequests.Command("listing")));
	}

	[Theory]
	[InlineData("command-override", "", false, false, false)]
	[InlineData("shell", "", true, false, true)]
	[InlineData("exec", "", false, true, true)]
	[InlineData("env", "", true, true, false)]
	[InlineData("from", "192.0.2.1", true, true, true)]
	[InlineData("comment", "laptop", true, true, true)]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task Attribute_RefusesItsRequests(string name, string value, bool exec, bool shell, bool environment)
	{
		await using ServerHost host = await StartAsync([Option(name, value)]);
		await using ClientPeer client = await LoginAsync(host);

		Assert.Equal(exec, await AskAsync(client, SshSessionRequests.Command("uptime")));
		Assert.Equal(shell, await AskAsync(client, SshSessionRequests.Shell()));
		Assert.Equal(environment, await AskAsync(client, SshSessionRequests.EnvironmentVariable("LANG", "C")));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task ForcedCommand_WithExecRefused_StillRunsForShell_AndTakesNoVariable()
	{
		await using ServerHost host = await StartAsync([Option("command-override", "backup"), Option("exec", string.Empty)]);
		await using ClientPeer client = await LoginAsync(host);

		Assert.False(await AskAsync(client, SshSessionRequests.Command("backup")));
		Assert.True(await AskAsync(client, SshSessionRequests.Shell()));
		// A variable could change what the command of the key does.
		Assert.False(await AskAsync(client, SshSessionRequests.EnvironmentVariable("PATH", "/tmp")));
		Assert.Equal("backup", Assert.Single(_handlers.Started).Command);
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task TwoForcedCommands_RunNeither()
	{
		await using ServerHost host = await StartAsync([Option("command-override", "backup"), Option("command-override", "listing")]);
		await using ClientPeer client = await LoginAsync(host);

		Assert.False(await AskAsync(client, SshSessionRequests.Command("backup")));
		Assert.False(await AskAsync(client, SshSessionRequests.Shell()));
		Assert.Empty(_handlers.Started);
	}

	[Theory]
	[InlineData("command-override", "backup", "accepting", false)]
	[InlineData("command-override", "backup", "publickey", false)]
	[InlineData("subsystem", "", "accepting", false)]
	[InlineData("subsystem", "other, accepting", "accepting", true)]
	[InlineData("subsystem", "other", "accepting", false)]
	[InlineData("comment", "laptop", "publickey", true)]
	// The subsystem adds keys, and one without restrictions would undo those of this one.
	[InlineData("from", "192.0.2.1", "publickey", false)]
	[InlineData("exec", "", "publickey", false)]
	[InlineData("exec", "", "publickey@p6r.com", false)]
	[InlineData("subsystem", "publickey", "publickey", true)]
	[Trait("Case", "TC-PKSUB-010")]
	public async Task Subsystem_StartsOnlyWhereTheKeyLetsIt(string name, string value, string subsystem, bool expected)
	{
		await using ServerHost host = await StartAsync([Option(name, value)]);
		await using ClientPeer client = await LoginAsync(host);

		Assert.Equal(expected, await AskAsync(client, SshSessionRequests.Subsystem(subsystem)));
	}

	// Listing the subsystem does not lift the other restrictions: a key added through it would carry none of them.
	[Theory]
	[InlineData("from", "192.0.2.1", "publickey")]
	[InlineData("command-override", "backup", "publickey")]
	[InlineData("port-forward", "", "publickey@p6r.com")]
	[InlineData(SshAuthorizedKeyOption.PERMIT_OPEN, "db.example:5432", "publickey")]
	[InlineData(SshAuthorizedKeyOption.PERMIT_LISTEN, "8022", "publickey")]
	[InlineData("exec", "", "publickey@p6r.com")]
	[Trait("Case", "TC-PKSUB-010")]
	public async Task RestrictedKey_IsRefusedThePublicKeySubsystem_EvenWhenItsListNamesIt(string name, string value, string subsystem)
	{
		await using ServerHost host = await StartAsync([Option(name, value), Option("subsystem", subsystem)]);
		await using ClientPeer client = await LoginAsync(host);

		Assert.False(await AskAsync(client, SshSessionRequests.Subsystem(subsystem)));
	}

	// The list says what may be started with the key; the forced command speaks of exec and shell.
	[Fact]
	[Trait("Case", "TC-PKSUB-010")]
	public async Task ListedSubsystem_StartsBesideAForcedCommand()
	{
		await using ServerHost host = await StartAsync([Option("command-override", "backup"), Option("subsystem", "accepting")]);
		await using ClientPeer client = await LoginAsync(host);

		Assert.True(await AskAsync(client, SshSessionRequests.Subsystem("accepting")));
	}

	[Theory]
	[InlineData("x11", "x11-req")]
	[InlineData("agent", "agent-req")]
	[InlineData("agent", "auth-agent-req")]
	[InlineData("agent", "auth-agent-req@openssh.com")]
	[InlineData("shell", "shell")]
	[InlineData("command-override", "exec")]
	[InlineData("command-override", "shell")]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task HandlerOfTheConsumer_IsNotReachedPastAnAttribute(string name, string request)
	{
		await using ServerHost host = await StartAsync([Option(name, name == "command-override" ? "backup" : string.Empty)], withPrograms: false);
		await using ClientPeer client = await LoginAsync(host);

		Assert.False(await AskAsync(client, Asking(request)));
	}

	[Theory]
	[InlineData("comment", "x11-req")]
	[InlineData("comment", "agent-req")]
	[InlineData("comment", "exec")]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task HandlerOfTheConsumer_IsReachedWithoutSuchAnAttribute(string name, string request)
	{
		await using ServerHost host = await StartAsync([Option(name, string.Empty)], withPrograms: false);
		await using ClientPeer client = await LoginAsync(host);

		Assert.True(await AskAsync(client, Asking(request)));
	}

	// A command has to be well formed to get as far as a handler.
	private static SshRequest Asking(string request) =>
		request == "exec" ? SshSessionRequests.Command("uptime") : new SshRequest(request, default, WantReply: true);

	// The handlers here are of the consumer, so a list of hosts or ports is not read: the attribute refuses all.
	[Theory]
	[InlineData("port-forward", "", false, true)]
	[InlineData("port-forward", "db.example", false, true)]
	[InlineData("reverse-forward", "", true, false)]
	[InlineData("reverse-forward", "8022", true, false)]
	[InlineData(SshAuthorizedKeyOption.PERMIT_OPEN, "db.example:5432", false, true)]
	[InlineData(SshAuthorizedKeyOption.PERMIT_LISTEN, "8022", true, false)]
	[InlineData("comment", "", true, true)]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task ForwardingAttribute_RefusesItsDirection(string name, string value, bool outward, bool back)
	{
		await using ServerHost host = await StartAsync([Option(name, value)]);
		await using ClientPeer client = await LoginAsync(host);

		bool opened = true;

		try
		{
			await using ISshChannel channel = await client.Connection.OpenChannelAsync("direct-tcpip", cancellationToken: Token);
		}
		catch (SshChannelOpenException)
		{
			opened = false;
		}

		SshRequestReply reply = await client.Connection.SendGlobalRequestAsync(new SshRequest("tcpip-forward", default, WantReply: true), Token);

		Assert.Equal(outward, opened);
		Assert.Equal(back, reply.Succeeded);
	}

	// What such a handler does with a session is out of sight, so a key that limits sessions does not reach it.
	[Theory]
	[InlineData("command-override", false)]
	[InlineData("shell", false)]
	[InlineData("exec", false)]
	[InlineData("env", false)]
	[InlineData("agent", false)]
	[InlineData("x11", false)]
	[InlineData("subsystem", false)]
	[InlineData("port-forward", true)]
	[InlineData("comment", true)]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task SessionChannelOfTheConsumer_OpensOnlyForAKeyThatLimitsNoSession(string name, bool expected)
	{
		await using ServerHost host = await StartAsync(
			[Option(name, string.Empty)],
			configure: static builder => builder.Services.AddSingleton<ISshChannelHandler>(new AcceptingChannels(SshChannelTypes.SESSION)));
		await using ClientPeer client = await LoginAsync(host);

		bool opened = true;

		try
		{
			await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		}
		catch (SshChannelOpenException)
		{
			opened = false;
		}

		Assert.Equal(expected, opened);
	}

	[Theory]
	[InlineData(true, SshMessageNumbers.USERAUTH_FAILURE)]
	[InlineData(false, SshMessageNumbers.USERAUTH_SUCCESS)]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task CriticalAttributeThatNothingEnforces_RefusesTheKey(bool critical, byte expected)
	{
		await using ServerHost host = await StartAsync([new SshAuthorizedKeyOption("no-such-attribute", string.Empty, critical)]);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		Assert.Equal(expected, (await client.PublicKeyAsync(ClientPeer.USER, _key, Token)).Number);
	}

	// The built-in verifier leaves such a key out; another one may only hand its list on.
	[Theory]
	[InlineData("192.0.2.1", SshMessageNumbers.USERAUTH_SUCCESS)]
	[InlineData("192.0.2.2", SshMessageNumbers.USERAUTH_FAILURE)]
	[Trait("Case", "TC-PKSUB-014")]
	public async Task SourceListOfAConsumersVerifier_IsEnforcedByTheServer(string listed, byte expected)
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers, configure: builder =>
			builder.UsePublicKeyVerifier(ServerHost.OWNER, new ListingVerifier(Option("from", listed))));
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(new IPEndPoint(IPAddress.Parse("192.0.2.1"), 50000)), Token);

		Assert.Equal(expected, (await client.PublicKeyAsync(ClientPeer.USER, _key, Token)).Number);
	}

	[Fact]
	[Trait("Case", "TC-AUTHKEYS-007")]
	public async Task ForcedCommand_GivesItsProgramWhatTheClientAskedToRun()
	{
		await using ServerHost host = await StartAsync([Option("command-override", "backup")]);
		await using ClientPeer client = await LoginAsync(host);

		Assert.True(await AskAsync(client, SshSessionRequests.Command("rm -rf /")));
		Assert.True(await AskAsync(client, SshSessionRequests.Shell()));

		ProgramDouble[] programs = [.. _handlers.Started];
		Assert.Equal("rm -rf /", programs[0].Session.Environment["SSH_ORIGINAL_COMMAND"]);
		Assert.False(programs[1].Session.Environment.ContainsKey("SSH_ORIGINAL_COMMAND"));
	}

	private static SshAuthorizedKeyOption Option(string name, string value) => new(name, value, IsCritical: true);

	private Task<ServerHost> StartAsync(
		SshAuthorizedKeyOption[] options,
		Func<SshAuthorizationRequest, bool>? allows = null,
		bool withPrograms = true,
		Action<ISshServerBuilder>? configure = null)
	{
		MemoryKeyStore store = new MemoryKeyStore().With(ClientPeer.USER, _key, options);

		return HandlerHost.StartAsync(Token, withPrograms ? _handlers : null, allows, builder =>
		{
			builder.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(ServerHost.OWNER, store));

			foreach (string subsystem in (string[])["accepting", "publickey", "publickey@p6r.com"])
			{
				builder.Services.AddSingleton<ISshSubsystem>(new AcceptingSubsystem(subsystem));
			}

			builder.Services.AddSingleton<ISshChannelHandler>(new AcceptingChannels("direct-tcpip"));
			builder.Services.AddSingleton<ISshGlobalRequestHandler>(new AcceptingForward());

			// A consumer's own handlers of session requests, which take the place of the server's.
			if (!withPrograms)
			{
				foreach (string request in (string[])["shell", "exec", "x11-req", "agent-req", "auth-agent-req", "auth-agent-req@openssh.com"])
				{
					builder.Services.AddSingleton<ISshChannelRequestHandler>(new AcceptingRequest(request));
				}
			}

			configure?.Invoke(builder);
		});
	}

	private async Task<ClientPeer> LoginAsync(ServerHost host)
	{
		ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(new IPEndPoint(IPAddress.Parse("192.0.2.1"), 50000)), Token);
		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await client.PublicKeyAsync(ClientPeer.USER, _key, Token)).Number);
		client.StartConnection();

		return client;
	}

	// Each request has a session of its own, as one session starts one program.
	private async Task<bool> AskAsync(ClientPeer client, SshRequest request)
	{
		ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		bool answer = await channel.SendRequestAsync(request, Token);
		_handlers.Started.LastOrDefault()?.End(new SshSessionExit { ExitStatus = 0 });
		await channel.DisposeAsync();

		return answer;
	}

	private sealed class ListingVerifier(SshAuthorizedKeyOption option) : ISshPublicKeyVerifier
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification { Accepted = true, Options = [option] });
	}

	private sealed class AcceptingSubsystem(string name) : ISshSubsystem
	{
		public string Name => name;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class AcceptingChannels(string type) : ISshChannelHandler
	{
		public string ChannelType => type;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
			await channel.Closed.ConfigureAwait(false);
		}
	}

	private sealed class AcceptingRequest(string name) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => name;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(true);
	}

	private sealed class AcceptingForward : ISshGlobalRequestHandler
	{
		public string RequestName => "tcpip-forward";

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
	}
}
