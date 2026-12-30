// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Keys;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Berth.Modules.Sftp;

public sealed class SftpContainerTest : IAsyncLifetime
{
	private readonly SftpContainer _sftpContainer = new SftpBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _sftpContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _sftpContainer.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task IsConnectedReturnsTrue()
	{
		// Given
		string host = _sftpContainer.Hostname;

		ushort port = _sftpContainer.GetMappedPublicPort(SftpBuilder.SFTP_PORT);

		ServiceCollection services = new();
		services.AddSshClient().UseUnknownHostKeyPolicy("GoldBull.Berth.Tests", new AcceptEveryHostKey());

		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			SshConnectionIdentity identity = new()
			{
				HostName = host,
				Port = port,
				UserName = SftpBuilder.DEFAULT_USERNAME,
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new DefaultPassword())] },
			};

			// When
			ISshConnection connection = await provider.GetRequiredService<ISshClient>()
				.ConnectAsync(identity, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			await using (connection.ConfigureAwait(true))
			{
#pragma warning disable GBSSH001 // SFTP is experimental.
				SshSftpClientFactory factory = new(new SshSftpClientOptions { Enabled = true });

				ISshSftpClient sftpClient = await factory.OpenAsync(connection, TestContext.Current.CancellationToken)
					.ConfigureAwait(true);

				// Then
				await using (sftpClient.ConfigureAwait(true))
				{
					Assert.False(connection.Closed.IsCompleted);
				}
#pragma warning restore GBSSH001
			}
		}
	}

	private sealed class AcceptEveryHostKey : ISshUnknownHostKeyPolicy
	{
		public ValueTask<bool> AcceptAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);
	}

	private sealed class DefaultPassword : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult<char[]?>(SftpBuilder.DEFAULT_PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) => ValueTask.FromResult<char[]?>(null);
	}
}
