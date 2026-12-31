// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.AotSmoke;

/// <summary>The client library, built by dependency injection, trusting the host keys of the run and no other.</summary>
internal sealed class SmokeClient : IAsyncDisposable, ISshHostKeyVerifier, ISshPasswordProvider
{
	private readonly SmokeServer _server;
	private readonly ServiceProvider _provider;

	public SmokeClient(SmokeServer server, Action<ISshAlgorithmsBuilder>? prefer = null)
	{
		_server = server;
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureAlgorithms(SmokeServer.AddAlgorithms);

		if (prefer is not null)
		{
			builder.ConfigureAlgorithms(prefer);
		}

		builder.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding(SmokeServer.OWNER));
		builder.ConfigureChannels(static channels => channels.AddSftpClient(SmokeServer.OWNER, static options => options.Enabled = true));
		builder.AddMiddleware(SmokeServer.OWNER, "sftp", new SmokeSftpClientMiddleware(server.Trace));
		_provider = services.BuildServiceProvider();
	}

	public ISshRegistry Registry => _provider.GetRequiredService<ISshRegistry>();

	public ISshSftpClientFactory Sftp => _provider.GetRequiredService<ISshSftpClientFactory>();

	public async Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken) =>
		await _provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = IPAddress.Loopback.ToString(),
				Port = _server.Port,
				UserName = SmokeServer.USER,
				HostTrust = new SshHostTrust { Verifier = this },
				Credentials = new SshCredentialSet
				{
					Methods = [new SshPasswordAuthenticationMethod(this)],
				},
			},
			cancellationToken);

	/// <summary>Sends random bytes through the server's copying command.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="length">The number of bytes.</param>
	/// <param name="cancellationToken">A token that cancels the run.</param>
	/// <returns>Whether the bytes came back unchanged and the command ended with status 0.</returns>
	public static async Task<bool> EchoesAsync(ISshConnection connection, int length, CancellationToken cancellationToken)
	{
		byte[] data = RandomNumberGenerator.GetBytes(length);
		await using ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, cancellationToken);
		await using ISshRemoteProgram program = await new SshSessionClient().StartCommandAsync(channel, "copy", cancellationToken: cancellationToken);
		Task<byte[]> reading = ReadToEndAsync(channel.Stream, cancellationToken);
		await channel.Stream.WriteAsync(data, cancellationToken);
		await channel.CompleteWritesAsync(cancellationToken);
		SshSessionExit exit = await program.Completion.WaitAsync(cancellationToken);
		byte[] back = await reading;

		return exit.ExitStatus == 0 && back.AsSpan().SequenceEqual(data);
	}

	private static async Task<byte[]> ReadToEndAsync(Stream stream, CancellationToken cancellationToken)
	{
		using MemoryStream all = new();
		await stream.CopyToAsync(all, cancellationToken);

		return all.ToArray();
	}

	public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<char[]?>(_server.Password.ToCharArray());

	// The password of a run never expires.
	public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<char[]?>(null);

	public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(new SshHostKeyVerification
		{
			Decision = _server.HostKeys.Any(key => key.Blob.Span.SequenceEqual(context.HostKey.Blob.Span)) ? SshHostKeyDecision.Trusted : SshHostKeyDecision.Unknown,
		});

	public ValueTask DisposeAsync() => _provider.DisposeAsync();
}
