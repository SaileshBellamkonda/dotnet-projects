// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Images;

public sealed class BuildContextTest : IDisposable
{
	private readonly string _contextDirectory = Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"));

	public BuildContextTest()
	{
		Directory.CreateDirectory(_contextDirectory);
	}

	public void Dispose() => Directory.Delete(_contextDirectory, true);

	[Fact]
	public async Task CreateImageShouldSucceedWhenContextContainsRequiredFiles()
	{
		// Given
		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithContextDirectory(_contextDirectory)
			.WithDockerfile("Dockerfile")
			.WithDockerfileDirectory("Assets/context/")
			.Build();

		// When
		await File.WriteAllBytesAsync(Path.Combine(_contextDirectory, "docker-entrypoint.sh"), [], TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		Exception? exception = await Record.ExceptionAsync(() => imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Null(exception);
	}

	[Fact]
	public async Task CreateImageShouldFailWhenContextDoesNotContainRequiredFiles()
	{
		// Given
		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithContextDirectory(_contextDirectory)
			.WithDockerfile("Dockerfile")
			.WithDockerfileDirectory("Assets/context/")
			.Build();

		// When
		Exception? exception = await Record.ExceptionAsync(() => imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.NotNull(exception);
	}
}
