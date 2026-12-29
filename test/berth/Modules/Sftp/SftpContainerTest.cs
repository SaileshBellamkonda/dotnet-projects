// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Sftp;

public sealed class SftpContainerTest : IAsyncLifetime
{
	private readonly SftpContainer _sftpContainer = new SftpBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _sftpContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _sftpContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task IsConnectedReturnsTrue()
	{
		// Given
		var host = _sftpContainer.Hostname;

		var port = _sftpContainer.GetMappedPublicPort(SftpBuilder.SFTP_PORT);

		using var sftpClient = new SftpClient(host, port, SftpBuilder.DEFAULT_USERNAME, SftpBuilder.DEFAULT_PASSWORD);

		// When
		await sftpClient.ConnectAsync(CancellationToken.None)
			.ConfigureAwait(true);

		// Then
		Assert.True(sftpClient.IsConnected);
	}
}
