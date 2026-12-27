// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Bigtable;

[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit runs public test classes only.")]
public sealed class BigtableContainerTest : IAsyncLifetime
{
	private readonly BigtableContainer _bigtableContainer = new BigtableBuilder(TestSession.GetImageFromDockerfile()).Build();

	public async ValueTask InitializeAsync()
	{
		await _bigtableContainer.StartAsync()
			.ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		return _bigtableContainer.DisposeAsync();
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task GetTableReturnsCreateTable()
	{
		// Given
		string projectId = Guid.NewGuid().ToString("D");

		string instanceId = Guid.NewGuid().ToString("D");

		string tableId = Guid.NewGuid().ToString("D");

		InstanceName instanceName = new InstanceName(projectId, instanceId);

		TableName tableName = new TableName(projectId, instanceId, tableId);

		ColumnFamily columnFamily = new ColumnFamily();
		columnFamily.GcRule = new GcRule();
		columnFamily.GcRule.MaxNumVersions = 1;

		Table table = new Table();
		table.Granularity = Table.Types.TimestampGranularity.Unspecified;
		table.ColumnFamilies.Add(nameof(columnFamily), columnFamily);

		BigtableTableAdminClientBuilder bigtableClientBuilder = new BigtableTableAdminClientBuilder();
		bigtableClientBuilder.Endpoint = _bigtableContainer.GetEmulatorEndpoint();
		bigtableClientBuilder.ChannelCredentials = ChannelCredentials.Insecure;

		// When
		BigtableTableAdminClient bigtableClient = await bigtableClientBuilder.BuildAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_ = await bigtableClient.CreateTableAsync(instanceName, tableName.TableId, table)
			.ConfigureAwait(true);

		Table actualTable = await bigtableClient.GetTableAsync(tableName)
			.ConfigureAwait(true);

		// Then
		Assert.NotNull(actualTable);
		Assert.Equal(projectId, actualTable.TableName.ProjectId);
		Assert.Equal(instanceId, actualTable.TableName.InstanceId);
		Assert.Equal(tableId, actualTable.TableName.TableId);
		Assert.Equal(_bigtableContainer.GetEmulatorEndpoint(), _bigtableContainer.GetConnectionString());
	}
}
