// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Interop.OpenSsh;
using GoldBull.Ssh.Interop.Peers;

namespace GoldBull.Ssh.Interop;

/// <summary>
/// Sessions against OpenSSH in both directions: output, error output, exit status and signal, more data than a window
/// holds, many channels on one connection, the shell and the terminal.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 5 and 6.
/// </para>
/// </remarks>
[Collection(nameof(OpenSshServerCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChannelInteropTests : IDisposable
{
	// Many times the window of a channel, so the data moves only while both ends adjust it (RFC 4254 section 5.2).
	private const int LARGE = 16 * 1024 * 1024;

	private readonly OpenSshServerFixture _server;
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ChannelInteropTests(OpenSshServerFixture server)
	{
		ArgumentNullException.ThrowIfNull(server);
		_server = server;
		_ = server.RequireContainer();
		_timeout.CancelAfter(TimeSpan.FromMinutes(2));
	}

	private CancellationToken Token => _timeout.Token;

	// The two outputs stay apart and the exit status arrives (RFC 4254 sections 5.2 and 6.10).
	[Fact]
	public async Task OurClient_OutputErrorAndStatus()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);

		(byte[] output, string error, SshSessionExit exit) =
			await OurClient.RunAsync(connection, "echo out; echo err >&2; exit 7", ReadOnlyMemory<byte>.Empty, Token);

		Assert.Equal("out\n", Encoding.ASCII.GetString(output));
		Assert.Equal("err\n", error);
		Assert.Equal(7u, exit.ExitStatus);
	}

	// A command that a signal ends reports the signal and no status (RFC 4254 section 6.10).
	[Fact]
	public async Task OurClient_ExitSignal()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);

		(_, _, SshSessionExit exit) = await OurClient.RunAsync(connection, "kill -TERM $$", ReadOnlyMemory<byte>.Empty, Token);

		Assert.Equal("TERM", exit.SignalName);
		Assert.Null(exit.ExitStatus);
	}

	[Fact]
	public async Task OurClient_MoreThanAWindow()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);

		await OurClient.AssertEchoesAsync(connection, LARGE, Token);
	}

	// Sessions that run at once on one connection do not mix (RFC 4254 section 5). Their server allows ten.
	[Fact]
	public async Task OurClient_ManyChannels()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);

		await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => OurClient.AssertEchoesAsync(connection, 1024 * 1024, Token)));
	}

	// A shell reads its commands from the channel (RFC 4254 section 6.5).
	[Fact]
	public async Task OurClient_Shell()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
		await using ISshRemoteProgram shell = await new SshSessionClient().StartShellAsync(channel, cancellationToken: Token);
		Task<byte[]> output = OurClient.ReadToEndAsync(channel.Stream, Token);

		await channel.Stream.WriteAsync("echo from-the-shell\nexit 3\n"u8.ToArray(), Token);
		SshSessionExit exit = await shell.Completion.WaitAsync(Token);

		Assert.Contains("from-the-shell", Encoding.ASCII.GetString(await output), StringComparison.Ordinal);
		Assert.Equal(3u, exit.ExitStatus);
	}

	// The terminal and its size are those that were asked for, and a later change reaches the program (RFC 4254 sections
	// 6.2 and 6.7).
	[Fact]
	public async Task OurClient_TerminalAndItsSize()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
		SshSessionRequest request = new() { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(100, 30) } };
		await using ISshRemoteProgram program = await new SshSessionClient()
			.StartCommandAsync(channel, "echo \"$TERM\"; stty size; read line; stty size", request, Token);
		StringBuilder seen = new();

		await ReadUntilAsync(channel.Stream, seen, "30 100");
		await program.ResizeAsync(new SshTerminalSize(120, 40), Token);
		await channel.Stream.WriteAsync("\n"u8.ToArray(), Token);
		await ReadUntilAsync(channel.Stream, seen, "40 120");

		Assert.StartsWith("xterm", seen.ToString(), StringComparison.Ordinal);
	}

	// A subsystem the server does not have is refused, and the caller learns it (RFC 4254 section 6.5).
	[Fact]
	public async Task OurClient_UnknownSubsystem()
	{
		await using OurClient client = new(_server);
		await using ISshConnection connection = await client.ConnectAsync(OpenSshServerFixture.SERVER_PORT, Token);
		await using ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);

		await Assert.ThrowsAsync<SshException>(() => new SshSessionClient().StartSubsystemAsync(channel, "no-such-subsystem", Token).AsTask());
	}

	// Their client keeps the two outputs apart and takes our exit status as its own.
	[Fact]
	public async Task TheirClient_OutputErrorAndStatus()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		// Without the log level their client adds notes of its own to the error output.
		(string output, long exitCode, string error) = await client.RunAsync(client.Ssh("-o LogLevel=ERROR", OurServer.REPORT), Token);

		Assert.Equal(OurServer.REPORT_STATUS, exitCode);
		Assert.Equal("out\n", output);
		Assert.Equal("err\n", error);
	}

	// Their client ends with status 255 for a program that a signal ended.
	[Fact]
	public async Task TheirClient_ExitSignal()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		(_, long exitCode, _) = await client.RunAsync(client.Ssh(string.Empty, OurServer.SIGNAL), Token);

		Assert.Equal(255, exitCode);
		Assert.Single(server.Commands);
	}

	[Fact]
	public async Task TheirClient_MoreThanAWindow()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		await client.AssertEchoesAsync(string.Empty, LARGE, Token);
	}

	// Their client shares one connection between several commands that run at once.
	[Fact]
	public async Task TheirClient_ManyChannels()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);
		const string SHARED = "-o ControlPath=shared";
		// A run that fails says how, on the error output: the last command alone gives the status of the script.
		string runs = string.Concat(Enumerable.Range(0, 4).Select(i =>
			$"({client.Ssh(SHARED, $"{OurServer.COPY} < in > out{i}")}; s=$?; cmp in out{i} >&2; c=$?; if [ $s$c = 00 ]; then echo same;"
				+ $" else echo \"run {i}: ssh $s, cmp $c, $(wc -c < out{i}) bytes\" >&2; fi) & "));

		(string output, long exitCode, string error) = await client.RunAsync(
			$"head -c 1048576 /dev/urandom > in && {client.Ssh($"{SHARED} -o ControlMaster=yes -o ControlPersist=60 -f -N", string.Empty)} > master.log 2>&1"
				+ $" && {{ {runs}wait; }}; cat master.log >&2; {client.Ssh($"{SHARED} -O exit", string.Empty)}",
			Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		int same = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Count(static line => line == "same");
		Assert.True(same == 4, $"{same} of 4 runs passed, the server took {server.Commands.Count} commands.\n{error}");
		Assert.Equal(4, server.Commands.Count);
		Assert.Single(server.Commands.Select(static command => command.Session.Channel.Connection).Distinct());
	}

	// The terminal their client asks for reaches the program (RFC 4254 section 6.2).
	[Fact]
	public async Task TheirClient_Terminal()
	{
		await using OurServer server = await OurServer.StartAsync(configure: null, Token);
		OpenSshClient client = await OpenSshClient.CreateAsync(_server, server, Token);

		(string output, long exitCode, string error) = await client.RunAsync(
			$"TERM=vt220 {client.Ssh("-tt", OurServer.TERMINAL)} < /dev/null",
			Token);

		OpenSshClient.AssertSucceeded(exitCode, error);
		Assert.Contains("vt220", output, StringComparison.Ordinal);
	}

	public void Dispose() => _timeout.Dispose();

	private async Task ReadUntilAsync(Stream stream, StringBuilder seen, string expected)
	{
		byte[] buffer = new byte[256];

		while (!seen.ToString().Contains(expected, StringComparison.Ordinal))
		{
			int read = await stream.ReadAsync(buffer, Token);
			Assert.True(read > 0, $"The output ended before '{expected}'.");
			seen.Append(Encoding.ASCII.GetString(buffer, 0, read));
		}
	}
}
