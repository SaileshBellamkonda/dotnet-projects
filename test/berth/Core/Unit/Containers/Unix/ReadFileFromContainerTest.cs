// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests.Unit
{
	using System;
	using System.IO;
	using System.Text;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;

	using Xunit;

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

			var dayOfWeek = DateTime.UtcNow.DayOfWeek.ToString();

			// When
			_ = await _container.ExecAsync(new[] { "/bin/sh", "-c", $"echo {dayOfWeek} > {dayOfWeekFilePath}" }, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			var fileContent = await _container.ReadFileAsync(dayOfWeekFilePath, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Equal(dayOfWeek, Encoding.Default.GetString(fileContent).TrimEnd());
		}

		[Fact]
		public Task AccessNotExistingFileThrowsFileNotFoundException()
		{
			return Assert.ThrowsAsync<FileNotFoundException>(() => _container.ReadFileAsync("/tmp/fileNotFound", TestContext.Current.CancellationToken));
		}

		[Fact]
		public Task AccessDirectoryThrowsInvalidOperationException()
		{
			return Assert.ThrowsAsync<InvalidOperationException>(() => _container.ReadFileAsync("/tmp", TestContext.Current.CancellationToken));
		}

		public async ValueTask InitializeAsync()
		{
			await _container.StartAsync()
					.ConfigureAwait(false);
		}

		public ValueTask DisposeAsync()
		{
			return _container.DisposeAsync();
		}
	}
}
