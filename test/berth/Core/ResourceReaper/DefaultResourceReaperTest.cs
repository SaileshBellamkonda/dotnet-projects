// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Tests
{
	using System;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Testing;

	using Xunit;

	[Collection(nameof(ResourceReaperCollection))]
	public sealed class DefaultResourceReaperTest : IAsyncLifetime
	{
		public async ValueTask InitializeAsync()
		{
			RuntimeSkips.IfNoEngineSocket();

			var resourceReaper = await ResourceReaper.GetAndStartDefaultAsync(null, ConsoleLogger.Instance, ct: TestContext.Current.CancellationToken)
				.ConfigureAwait(false);

			await resourceReaper!.DisposeAsync()
				.ConfigureAwait(false);

			// Disposing stops the container and the engine removes it later; the next reaper takes the same name.
			var name = "testcontainers-ryuk-" + ResourceReaper.DefaultSessionId.ToString("D");

			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

			while (DockerCli.ResourceExists(DockerCli.DockerResource.Container, name))
			{
				await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token)
					.ConfigureAwait(false);
			}
		}

		public ValueTask DisposeAsync()
		{
			return ValueTask.CompletedTask;
		}

		public static bool ResourceReaperIsDisabled => !TestcontainersSettings.ResourceReaperEnabled;

		[Theory]
		[InlineData(true, SkipWhen = nameof(ResourceReaperIsDisabled), Skip = "The resource reaper is turned off (TESTCONTAINERS_RYUK_DISABLED or ryuk.disabled), so no reaper starts.")]
		[InlineData(false)]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public async Task ContainerCleanUpStartsDefaultResourceReaper(bool resourceReaperEnabled)
		{
			// Given
			var container = new ContainerBuilder(CommonImages.Alpine)
				.WithEntrypoint(CommonCommands.SleepInfinity)
				.WithAutoRemove(true)
				.WithCleanUp(resourceReaperEnabled)
				.Build();

			// When
			await container.StartAsync(TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			await container.StopAsync(TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Equal(resourceReaperEnabled, DockerCli.ResourceExists(DockerCli.DockerResource.Container, "testcontainers-ryuk-" + ResourceReaper.DefaultSessionId.ToString("D")));
		}

		[Fact]
		[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
		public async Task ClosedConnectionTerminatesResourceReaperConnection()
		{
			// Given
			var runtime = RuntimeProvider.Get(null);

			var connectionTerminated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			EventHandler<ResourceReaperStateEventArgs> stateChanged = (_, e) =>
			{
				if (ResourceReaperState.ConnectionTerminated.Equals(e.State))
				{
					connectionTerminated.TrySetResult(true);
				}
			};

			var resourceReaper = await ResourceReaper.GetAndStartDefaultAsync(null, ConsoleLogger.Instance, ct: TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			ResourceReaper.StateChanged += stateChanged;

			try
			{
				// When
				await runtime.Containers.RemoveAsync("testcontainers-ryuk-" + ResourceReaper.DefaultSessionId.ToString("D"), TestContext.Current.CancellationToken)
					.ConfigureAwait(true);

				var completedTask = await Task.WhenAny(connectionTerminated.Task, Task.Delay(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken))
					.ConfigureAwait(true);

				// Then
				Assert.Equal(connectionTerminated.Task, completedTask);
			}
			finally
			{
				ResourceReaper.StateChanged -= stateChanged;

				await resourceReaper!.DisposeAsync()
					.ConfigureAwait(true);
			}
		}
	}
}
