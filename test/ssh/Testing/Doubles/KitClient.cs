// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Testing.Doubles;

/// <summary>A client of the libraries, set up as a consumer of the testing package would.</summary>
internal sealed class KitClient : IAsyncDisposable
{
	public const string OWNER = "test";
	public const string USER = "alice";
	public const string PASSWORD = "correct horse";

	private readonly ServiceProvider _provider;

	public KitClient(ISshCarrierConnector connector, Action<ISshClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, connector));
		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Connects with a password, trusting the one host key given, or with the client's own trust when none is.</summary>
	public Task<ISshConnection> ConnectAsync(SshPublicKey? hostKey, CancellationToken cancellationToken) =>
		_provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.test",
				UserName = USER,
				HostTrust = hostKey is null ? null : new SshHostTrust { Verifier = new PinnedKey(hostKey) },
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new Password())] },
			},
			cancellationToken).AsTask();

	/// <summary>Runs a command and returns its output and exit status.</summary>
	public async Task<(string Output, uint? ExitStatus)> RunAsync(ISshConnection connection, string command, CancellationToken cancellationToken)
	{
		ISshRemoteProgram program = await StartAsync(connection, command, cancellationToken).ConfigureAwait(false);
		using MemoryStream output = new();
		await program.Channel.Stream.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
		SshSessionExit exit = await program.Completion.WaitAsync(cancellationToken).ConfigureAwait(false);

		return (Encoding.UTF8.GetString(output.ToArray()), exit.ExitStatus);
	}

	public async Task<ISshRemoteProgram> StartAsync(ISshConnection connection, string command, CancellationToken cancellationToken)
	{
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken).ConfigureAwait(false);

		return await _provider.GetRequiredService<ISshSessionClient>()
			.StartCommandAsync(channel, command, cancellationToken: cancellationToken)
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync() => _provider.DisposeAsync();

	/// <summary>A registry and a host key for transports that a test runs itself.</summary>
	internal sealed class Transports : IDisposable
	{
		private readonly ServiceProvider _provider;
		private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		public Transports()
		{
			ServiceCollection services = new();
			services.AddSsh();
			_provider = services.BuildServiceProvider();
		}

		public Task<SshTransport> AcceptAsync(ISshCarrier carrier, CancellationToken cancellationToken) =>
			SshTransport.AcceptAsync(
				carrier,
				new SshServerTransportOptions { Registry = _provider.GetRequiredService<ISshRegistry>(), HostKeys = [_hostKey] },
				cancellationToken).AsTask();

		public Task<SshTransport> ConnectAsync(ISshCarrier carrier, CancellationToken cancellationToken) =>
			SshTransport.ConnectAsync(
				carrier,
				new SshClientTransportOptions
				{
					Registry = _provider.GetRequiredService<ISshRegistry>(),
					HostName = "server.example.test",
					HostKeyVerifier = new PinnedKey(_hostKey.PublicKey),
				},
				cancellationToken).AsTask();

		public void Dispose()
		{
			_hostKey.Dispose();
			_provider.Dispose();
		}
	}

	private sealed class PinnedKey(SshPublicKey trusted) : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification
			{
				Decision = context.HostKey.Blob.Span.SequenceEqual(trusted.Blob.Span) ? SshHostKeyDecision.Trusted : SshHostKeyDecision.Unknown,
			});
	}

	private sealed class Password : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}
}
