// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>Proves what <c>AddOpsRotaPlusHealthChecks</c> registers.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpsRotaPlusHealthCheckTests
{
	[Fact]
	public void TheCheck_IsRegisteredOnce_UnderItsNameAndTags()
	{
		ServiceCollection services = new();

		_ = services.AddHealthChecks().AddOpsRotaPlusHealthChecks("rota-schema", null, "ready", "db");

		using ServiceProvider provider = services.BuildServiceProvider();
		HealthCheckRegistration registration = Assert.Single(provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations);
		Assert.Equal("rota-schema", registration.Name);
		Assert.Equal(["db", "ready"], registration.Tags.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void ABlankName_IsRefused()
	{
		_ = Assert.Throws<ArgumentException>(static () => new ServiceCollection().AddHealthChecks().AddOpsRotaPlusHealthChecks(" "));
	}
}

/// <summary>Proves what the registered check reports against a real server.</summary>
/// <param name="fixture">The shared container fixture.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpsRotaPlusHealthCheckDockerTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Theory]
	[InlineData(null)]
	[InlineData("stores")]
	public async Task ADatabaseBuiltWithTheScripts_IsHealthy(string? serviceKey)
	{
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
		await using (dataSource.ConfigureAwait(true))
		{
			HealthReportEntry entry = await CheckAsync(dataSource, serviceKey).ConfigureAwait(true);

			Assert.Equal(HealthStatus.Healthy, entry.Status);
			Assert.Equal("opsrotaplus", entry.Data["schema"]);
		}
	}

	[Fact]
	public async Task AnEmptyDatabase_IsUnhealthy()
	{
		ScratchDatabase empty = await ScratchDatabase.CreateAsync(fixture.ConnectionString, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await using (empty.ConfigureAwait(true))
		{
			HealthReportEntry entry = await CheckAsync(empty.DataSource, serviceKey: null).ConfigureAwait(true);

			Assert.Equal(HealthStatus.Unhealthy, entry.Status);
			Assert.Equal(0, entry.Data["version"]);
		}
	}

	private static async Task<HealthReportEntry> CheckAsync(NpgsqlDataSource dataSource, string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddLogging();

		if (serviceKey is null)
		{
			services.AddSingleton(dataSource);
		}
		else
		{
			services.AddKeyedSingleton(serviceKey, dataSource);
		}

		_ = services.AddHealthChecks().AddOpsRotaPlusHealthChecks("schema", serviceKey);
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(false))
		{
			HealthReport report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

			return report.Entries["schema"];
		}
	}
}
