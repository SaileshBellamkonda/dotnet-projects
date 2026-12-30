// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using QuestDB.Senders;

namespace GoldBull.Berth.Modules.QuestDb;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class QuestDbContainerTest(QuestDbContainerTest.QuestDbDefaultFixture fixture)
{
	// # --8<-- [start:UseQuestDbContainer]
	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public void ConnectionStateReturnsOpen()
	{
		// Given
		using DbConnection connection = fixture.CreateConnection();

		// When
		connection.Open();

		// Then
		Assert.Equal(ConnectionState.Open, connection.State);
		Assert.Equal(fixture.Container.GetConnectionString(), fixture.Container.GetConnectionString(ConnectionMode.Host));
	}

	[Fact]
	[Trait(nameof(DockerCli.DockerPlatform), nameof(DockerCli.DockerPlatform.Linux))]
	public async Task IlpIngestReturnsRecord()
	{
		// Given
		using CancellationTokenSource cts = new(TimeSpan.FromMinutes(1));

		Uri ilpAddress = new(fixture.Container.GetIlpAddress());

		ISender sender = Sender.New($"tcp::addr={ilpAddress.Host}:{ilpAddress.Port};");
		await using (sender.ConfigureAwait(true))
		{
			await using DbCommand createTableCommand = fixture.CreateCommand("CREATE TABLE sensors (id SYMBOL, temperature DOUBLE, ts TIMESTAMP) TIMESTAMP(ts) PARTITION BY DAY WAL;");

			await using DbCommand selectTemperatureCommand = fixture.CreateCommand("SELECT temperature FROM sensors;");

			_ = await createTableCommand.ExecuteNonQueryAsync(cts.Token)
				.ConfigureAwait(true);

			// When
#pragma warning disable CS0618 // The copied test sends no timestamp; the replacement would change what is sent.
			await sender.Table("sensors").Symbol("id", "1").Column("temperature", 21.5).AtNowAsync(cts.Token)
				.ConfigureAwait(true);
#pragma warning restore CS0618

			await sender.SendAsync(cts.Token)
				.ConfigureAwait(true);

			// Then
			object? temperature;

			do
			{
				temperature = await selectTemperatureCommand.ExecuteScalarAsync(cts.Token)
					.ConfigureAwait(true);
			}
			while (temperature == null);

			Assert.Equal(21.5, temperature);
		}
	}
	// # --8<-- [end:UseQuestDbContainer]

	public class QuestDbDefaultFixture(IMessageSink messageSink)
		: DbContainerFixture<QuestDbBuilder, QuestDbContainer>(messageSink)
	{
		protected override QuestDbBuilder Configure()
			=> new(TestSession.GetImageFromDockerfile());

		public override DbProviderFactory DbProviderFactory
			=> NpgsqlFactory.Instance;
	}

	[UsedImplicitly]
	public class QuestDbWaitForDatabaseFixture(IMessageSink messageSink)
		: QuestDbDefaultFixture(messageSink)
	{
		protected override QuestDbBuilder Configure()
			=> base.Configure().WithWaitStrategy(Wait.ForUnixContainer().UntilDatabaseIsAvailable(DbProviderFactory));
	}

	[UsedImplicitly]
	public sealed class QuestDbDefaultConfiguration(QuestDbDefaultFixture fixture)
		: QuestDbContainerTest(fixture), IClassFixture<QuestDbDefaultFixture>;

	[UsedImplicitly]
	public sealed class QuestDbWaitForDatabaseConfiguration(QuestDbWaitForDatabaseFixture fixture)
		: QuestDbContainerTest(fixture), IClassFixture<QuestDbWaitForDatabaseFixture>;
}
