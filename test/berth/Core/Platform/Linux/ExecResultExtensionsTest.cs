// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

public sealed class ExecResultExtensionsTest : IAsyncLifetime
{
	private readonly IContainer _container = new ContainerBuilder(CommonImages.Alpine)
		.WithCommand(CommonCommands.SleepInfinity)
		.Build();

	public async ValueTask InitializeAsync() => await _container.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _container.DisposeAsync();

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ExecAsyncShouldSucceedWhenCommandReturnsZeroExitCode()
	{
		// Given
		string[] command = new[] { "true" };

		// When
		Exception? exception = await Record.ExceptionAsync(() => _container.ExecAsync(command, TestContext.Current.CancellationToken)
			.ThrowOnFailure())
			.ConfigureAwait(true);

		// Then
		Assert.Null(exception);
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ExecAsyncShouldThrowExecFailedExceptionWhenCommandFails()
	{
		// Given
		string[] command = new[] { "/bin/sh", "-c", "echo out; echo err >&2; exit 1" };

		// When
		ExecFailedException exception = await Assert.ThrowsAsync<ExecFailedException>(() => _container.ExecAsync(command, TestContext.Current.CancellationToken)
			.ThrowOnFailure())
			.ConfigureAwait(true);

		// Then
		Assert.Equal(1, exception.ExecResult.ExitCode);
		Assert.Equal("out", exception.ExecResult.Stdout.Trim());
		Assert.Equal("err", exception.ExecResult.Stderr.Trim());
	}
}
