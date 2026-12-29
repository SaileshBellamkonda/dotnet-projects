// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>Pseudo-terminal and environment requests.</summary>
public sealed partial class HandlerTests
{
	private const byte ECHO = 53;
	private const byte ICANON = 51;
	private const byte INPUT_SPEED = 128;

	[Fact]
	[Trait("Case", "TC-SESSION-011")]
	public async Task PseudoTerminal_ThenShell_GivesTheHandlerTheValues()
	{
		SshTerminalRequest asked = new()
		{
			Type = "xterm-256color",
			Size = new SshTerminalSize(120, 40, 960, 800),
			Modes = [new SshTerminalMode(ECHO, 1), new SshTerminalMode(INPUT_SPEED, 38400)],
		};

		SshTerminalRequest seen = await StartShellWithTerminalAsync(asked);

		Assert.Equal(asked.Type, seen.Type);
		Assert.Equal(asked.Size, seen.Size);
		Assert.Equal(asked.Modes, seen.Modes);
	}

	[Theory]
	[InlineData(0u, 0u, 640u, 480u)]
	[InlineData(80u, 24u, 0u, 0u)]
	[Trait("Case", "TC-SESSION-012")]
	public async Task PseudoTerminal_WithZeroDimensions_IsAcceptedAndPassedAsSent(uint columns, uint rows, uint width, uint height)
	{
		SshTerminalRequest seen = await StartShellWithTerminalAsync(new SshTerminalRequest { Type = "vt100", Size = new SshTerminalSize(columns, rows, width, height) });

		Assert.Equal(new SshTerminalSize(columns, rows, width, height), seen.Size);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-013")]
	public async Task PseudoTerminal_WithVeryLargeDimensions_IsClamped()
	{
		SshTerminalRequest seen = await StartShellWithTerminalAsync(new SshTerminalRequest
		{
			Type = "vt100",
			Size = new SshTerminalSize(uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue),
		});

		Assert.Equal(new SshTerminalSize(32767, 32767, 32767, 32767), seen.Size);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-044")]
	public async Task PseudoTerminal_WithAFlagOutOfRange_SkipsThatModeOnly()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		byte[] modes = new PeerDataWriter()
			.WriteByte(ECHO).WriteUInt32(2)
			.WriteByte(ICANON).WriteUInt32(0)
			.WriteByte(INPUT_SPEED).WriteUInt32(38400)
			.WriteByte(0)
			.ToArray();
		byte[] data = new PeerDataWriter().WriteString("vt100").WriteUInt32(80).WriteUInt32(24).WriteUInt32(0).WriteUInt32(0).WriteString(modes).ToArray();

		Assert.True(await channel.SendRequestAsync(new SshRequest(SshSessionRequestNames.PSEUDO_TERMINAL, data, WantReply: true), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		SshTerminalRequest seen = Assert.IsType<SshTerminalRequest>(Assert.Single(_handlers.Started).Session.Terminal);
		Assert.Equal([new SshTerminalMode(ICANON, 0), new SshTerminalMode(INPUT_SPEED, 38400)], seen.Modes);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-022")]
	public async Task Environment_AllowedVariable_ReachesTheProgram()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", "de_DE.UTF-8"), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		Assert.Equal("de_DE.UTF-8", Assert.Single(_handlers.Started).Session.Environment["LANG"]);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-023")]
	public async Task Environment_WithoutAGrant_IsRefused()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers, static request => request.RequestName != "env");
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		foreach (string name in new[] { "PATH", "LD_PRELOAD", "LANG" })
		{
			Assert.False(await channel.SendRequestAsync(SshSessionRequests.EnvironmentVariable(name, "value"), Token));
		}

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		Assert.Empty(Assert.Single(_handlers.Started).Session.Environment);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-024")]
	public async Task Environment_PastTheLimitsOrMalformed_IsRefused()
	{
		await using ServerHost host = await HandlerHost.StartAsync(
			Token,
			_handlers,
			static request => request.RequestName != "env" || (request.Target?.StartsWith("LC_", StringComparison.Ordinal) ?? false),
			builder => builder.UpdateSessionOptions(ServerHost.OWNER, static options =>
			{
				options.MaximumEnvironmentVariables = 32;
				options.MaximumEnvironmentValueLength = 4096;
			}));
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.False(await SetAsync(channel, "LC_A=B", "value"));
		Assert.False(await SetAsync(channel, "LC_A\0B", "value"));
		Assert.False(await SetAsync(channel, "LC_LONG", new string('a', 4097)));

		for (int i = 0; i < 40; i++)
		{
			Assert.Equal(i < 32, await SetAsync(channel, $"LC_{i}", "value"));
		}

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		IReadOnlyDictionary<string, string> seen = Assert.Single(_handlers.Started).Session.Environment;
		Assert.Equal(Enumerable.Range(0, 32).Select(static i => $"LC_{i}").Order(StringComparer.Ordinal), seen.Keys.Order(StringComparer.Ordinal));
	}

	// Written by hand, so that names the client library would not build still reach the server.
	private ValueTask<bool> SetAsync(ISshChannel channel, string name, string value) => channel.SendRequestAsync(
		new SshRequest(SshSessionRequestNames.ENVIRONMENT, new PeerDataWriter().WriteString(name).WriteString(value).ToArray(), WantReply: true),
		Token);

	private async Task<SshTerminalRequest> StartShellWithTerminalAsync(SshTerminalRequest terminal)
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.PseudoTerminal(terminal), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		return Assert.IsType<SshTerminalRequest>(Assert.Single(_handlers.Started).Session.Terminal);
	}
}
