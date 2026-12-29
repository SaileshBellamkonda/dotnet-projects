// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Containers.Unix;

public sealed class ReadFileFromContainerTest : IAsyncLifetime
{
	private readonly IContainer _container = new ContainerBuilder("alpine")
		.WithEntrypoint(CommonCommands.SleepInfinity)
		.Build();

	[Fact]
	public async Task ReadExistingFile()
	{
		// Given
		const string dayOfWeekFilePath = "/tmp/dayOfWeek";

		string dayOfWeek = DateTime.UtcNow.DayOfWeek.ToString();

		// When
		_ = await _container.ExecAsync(new[] { "/bin/sh", "-c", $"echo {dayOfWeek} > {dayOfWeekFilePath}" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		byte[] fileContent = await _container.ReadFileAsync(dayOfWeekFilePath, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(dayOfWeek, Encoding.Default.GetString(fileContent).TrimEnd());
	}

	[Fact]
	public Task AccessNotExistingFileThrowsFileNotFoundException() => Assert.ThrowsAsync<FileNotFoundException>(() => _container.ReadFileAsync("/tmp/fileNotFound", TestContext.Current.CancellationToken));

	[Fact]
	public Task AccessDirectoryThrowsInvalidOperationException() => Assert.ThrowsAsync<InvalidOperationException>(() => _container.ReadFileAsync("/tmp", TestContext.Current.CancellationToken));

	public async ValueTask InitializeAsync() => await _container.StartAsync()
				.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _container.DisposeAsync();
}
