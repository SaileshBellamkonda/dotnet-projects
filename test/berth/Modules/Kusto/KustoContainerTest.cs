// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

// Explicit, so that nothing starts the image unasked: the emulator terms forbid use for commercial, non-profit or
// revenue-generating activities.

using System.Data;

namespace GoldBull.Berth.Modules.Kusto;

public sealed class KustoContainerTest : IAsyncLifetime
{
	private readonly KustoContainer _kustoContainer = new KustoBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync() => await _kustoContainer.StartAsync()
			.ConfigureAwait(false);

	public ValueTask DisposeAsync() => _kustoContainer.DisposeAsync();

	[Fact(Explicit = true)]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task ShowDatabaseReturnsDefaultDbInformation()
	{
		// Given
		using ICslAdminProvider client = KustoClientFactory.CreateCslAdminProvider(_kustoContainer.GetConnectionString());

		// When
		using IDataReader dataReader = await client.ExecuteControlCommandAsync("NetDefaultDB", CslCommandGenerator.GenerateDatabaseShowCommand())
			.ConfigureAwait(true);

		_ = dataReader.Read();

		// Then
		Assert.Equal("DatabaseName", dataReader.GetName(0));
		Assert.Equal("NetDefaultDB", dataReader.GetString(0));
		Assert.Equal(_kustoContainer.GetConnectionString(), _kustoContainer.GetConnectionString(ConnectionMode.Host));
	}
}
