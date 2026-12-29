// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.MongoDb;

public sealed class MongoDbReplicaSetReadinessTest : IAsyncLifetime
{
	private const string READINESS_MESSAGES_SCRIPT_CONTENT = "#!/bin/sh\necho 'Waiting for connections'\necho 'Waiting for connections'\n";

	private const string READINESS_MESSAGES_SCRIPT_FILE_PATH = "/docker-entrypoint-initdb.d/00-readiness-messages.sh";

	private readonly MongoDbContainer _mongoDbContainer = new MongoDbBuilder(TestSession.GetImageFromDockerfile())
		.WithReplicaSet()
		.WithResourceMapping(Encoding.Default.GetBytes(READINESS_MESSAGES_SCRIPT_CONTENT), FilePath.Of(READINESS_MESSAGES_SCRIPT_FILE_PATH), fileMode: Unix.FILE_MODE755)
		.Build();

	public async ValueTask InitializeAsync()
	{
		await _mongoDbContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _mongoDbContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task StartsWithAdditionalReadinessMessages()
	{
		// Given
		const string scriptContent = "rs.status().ok;";

		// When
		var execResult = await _mongoDbContainer.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.Empty(execResult.Stderr);
	}
}
