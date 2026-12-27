// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Terminal;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>Logs accounts in to a server with a terminal handler and runs commands as they would.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class UserSessions
{
	public static Task<LoginServer> StartAsync() => LoginServer.StartAsync(more: static builder => builder.UseTerminalHandler("test"));

	[SupportedOSPlatform("linux")]
	public static async Task<ISshConnection> LoginAsync(LoginServer server, string user = PamSessions.USER) =>
		(ISshConnection)await server.PasswordAsync(user, PamSessions.PASSWORD);

	public static async Task<ISshRemoteProgram> StartCommandAsync(
		ISshConnection connection,
		string command,
		SshSessionRequest? request = null)
	{
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: TestContext.Current.CancellationToken);

		return await new SshSessionClient().StartCommandAsync(channel, command, request, TestContext.Current.CancellationToken);
	}

	/// <summary>Sends the input, then reads both outputs to their end and waits for the exit.</summary>
	public static async Task<(string Output, string Errors, SshSessionExit Exit)> FinishAsync(
		ISshRemoteProgram program,
		string input = "")
	{
		CancellationToken token = TestContext.Current.CancellationToken;
		Task<string> output = ReadAsync(program.Channel.Stream);
		Task<string> errors = ReadAsync(program.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR));

		if (input.Length > 0)
		{
			await program.Channel.Stream.WriteAsync(Encoding.UTF8.GetBytes(input), token);
		}

		await program.Channel.CompleteWritesAsync(token);
		SshSessionExit exit = await program.Completion.WaitAsync(TimeSpan.FromSeconds(60), token);

		return (await output, await errors, exit);
	}

	public static async Task<string> OutputAsync(ISshConnection connection, string command, SshSessionRequest? request = null)
	{
		await using ISshRemoteProgram program = await StartCommandAsync(connection, command, request);

		return (await FinishAsync(program)).Output;
	}

	private static async Task<string> ReadAsync(Stream stream)
	{
		using StreamReader reader = new(stream, Encoding.UTF8, leaveOpen: true);

		return await reader.ReadToEndAsync(TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(60));
	}
}
