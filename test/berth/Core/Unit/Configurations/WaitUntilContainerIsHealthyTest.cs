// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Unit.Configurations;

[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The expected value is in lower case.")]
public sealed class WaitUntilContainerIsHealthyTest(HealthCheckFixture image) : IClassFixture<HealthCheckFixture>
{
	private readonly IImage _image = image;

	[Fact]
	public async Task ContainerHealthCheckShouldBeHealthy()
	{
		// Given
		IContainer container = new ContainerBuilder(_image)
			.WithEnvironment("START_HEALTHY", bool.TrueString.ToLowerInvariant())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilContainerIsHealthy(10))
			.Build();

		// When
		await container.StartAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(ContainerHealthStatus.Healthy, container.Health);
	}

	[Fact]
	public async Task ContainerHealthCheckShouldBeUnhealthy()
	{
		// Given
		IContainer container = new ContainerBuilder(_image)
			.WithEnvironment("START_HEALTHY", bool.FalseString.ToLowerInvariant())
			.WithWaitStrategy(Wait.ForUnixContainer().UntilContainerIsHealthy(10))
			.Build();

		// When
		_ = await Record.ExceptionAsync(() => container.StartAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Equal(ContainerHealthStatus.Unhealthy, container.Health);
	}
}
