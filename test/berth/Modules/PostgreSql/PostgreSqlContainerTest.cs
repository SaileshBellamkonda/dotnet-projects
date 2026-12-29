// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.PostgreSql;

[SuppressMessage("Design", "CA1034:Nested types should not be visible", Justification = "Nested classes group the tests of one subject.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public abstract class PostgreSqlContainerTest(PostgreSqlContainerTest.PostgreSqlDefaultFixture fixture)
{
	private static readonly string _serverCertificateFilePath = Certificates.Instance.GetFilePath("server", "server.crt");

	private static readonly string _serverCertificateKeyFilePath = Certificates.Instance.GetFilePath("server", "server.key");

	private static readonly string _caCertificateFilePath = Certificates.Instance.GetFilePath("ca", "ca.crt");

	// # --8<-- [start:UsePostgreSqlContainer]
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
	public async Task ExecScriptReturnsSuccessful()
	{
		// Given
		const string scriptContent = "SELECT 1;";

		// When
		ExecResult execResult = await fixture.Container.ExecScriptAsync(scriptContent, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(0L.Equals(execResult.ExitCode), execResult.Stderr);
		Assert.Empty(execResult.Stderr);
	}
	// # --8<-- [end:UsePostgreSqlContainer]

	public sealed class ReuseContainerTest(PostgreSqlContainerTest.PostgreSqlDefaultFixture fixture) : IClassFixture<PostgreSqlDefaultFixture>, IDisposable
	{
		private readonly CancellationTokenSource _cts = new(TimeSpan.FromMinutes(1));

		[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "xUnit owns the fixture and disposes it.")]
		private readonly PostgreSqlDefaultFixture _fixture = fixture;

		public void Dispose() => _cts.Dispose();

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public async Task StopsAndStartsContainerSuccessful(int _)
		{
			await _fixture.Container.StopAsync(_cts.Token)
				.ConfigureAwait(true);

			await _fixture.Container.StartAsync(_cts.Token)
				.ConfigureAwait(true);

			Assert.False(_cts.IsCancellationRequested);
		}
	}

	public class PostgreSqlDefaultFixture(IMessageSink messageSink)
		: DbContainerFixture<PostgreSqlBuilder, PostgreSqlContainer>(messageSink)
	{
		protected override PostgreSqlBuilder Configure()
			=> new(TestSession.GetImageFromDockerfile());

		public override DbProviderFactory DbProviderFactory
			=> NpgsqlFactory.Instance;
	}

	[UsedImplicitly]
	public class PostgreSqlWaitForDatabaseFixture(IMessageSink messageSink)
		: PostgreSqlDefaultFixture(messageSink)
	{
		protected override PostgreSqlBuilder Configure()
			=> base.Configure().WithWaitStrategy(Wait.ForUnixContainer().UntilDatabaseIsAvailable(DbProviderFactory));
	}

	[UsedImplicitly]
	public class PostgreSqlSslRequireFixture(IMessageSink messageSink)
		: PostgreSqlDefaultFixture(messageSink)
	{
		protected override PostgreSqlBuilder Configure()
			=> base.Configure().WithSsl(_serverCertificateFilePath, _serverCertificateKeyFilePath);

		public override string ConnectionString
		{
			get
			{
				var connectionStringBuilder = new NpgsqlConnectionStringBuilder(base.ConnectionString)
				{
					SslMode = SslMode.Require
				};
				return connectionStringBuilder.ConnectionString;
			}
		}
	}

	[UsedImplicitly]
	public class PostgreSqlSslVerifyCaFixture(IMessageSink messageSink)
		: PostgreSqlDefaultFixture(messageSink)
	{
		// # --8<-- [start:PostgreSqlSslBuilder]
		protected override PostgreSqlBuilder Configure()
			=> base.Configure().WithSsl(_serverCertificateFilePath, _serverCertificateKeyFilePath, _caCertificateFilePath);
		// # --8<-- [end:PostgreSqlSslBuilder]

		public override string ConnectionString
		{
			get
			{
				// # --8<-- [start:PostgreSqlSslConnectionString]
				var connectionStringBuilder = new NpgsqlConnectionStringBuilder(base.ConnectionString)
				{
					SslMode = SslMode.VerifyCA,
					RootCertificate = _caCertificateFilePath
				};
				return connectionStringBuilder.ConnectionString;
				// # --8<-- [end:PostgreSqlSslConnectionString]
			}
		}
	}

	[UsedImplicitly]
	public class PostgreSqlSslVerifyFullFixture(IMessageSink messageSink)
		: PostgreSqlDefaultFixture(messageSink)
	{
		protected override PostgreSqlBuilder Configure()
			=> base.Configure().WithSsl(_serverCertificateFilePath, _serverCertificateKeyFilePath, _caCertificateFilePath);

		public override string ConnectionString
		{
			get
			{
				// # --8<-- [start:PostgreSqlSslVerifyFull]
				var connectionStringBuilder = new NpgsqlConnectionStringBuilder(base.ConnectionString)
				{
					SslMode = SslMode.VerifyFull,
					RootCertificate = _caCertificateFilePath
				};
				return connectionStringBuilder.ConnectionString;
				// # --8<-- [end:PostgreSqlSslVerifyFull]
			}
		}
	}

	[UsedImplicitly]
	public class PostgreSqlSslAlpineFixture(IMessageSink messageSink)
		: PostgreSqlSslVerifyFullFixture(messageSink)
	{
		protected override PostgreSqlBuilder Configure()
			=> base.Configure().WithImage(TestSession.GetImageFromDockerfile(stage: "v15_17-alpine"));
	}

	[UsedImplicitly]
	public class PostgreSqlSslNonRootFixture(IMessageSink messageSink)
		: PostgreSqlSslAlpineFixture(messageSink)
	{
		protected override PostgreSqlBuilder Configure()
			=> base.Configure().WithCreateParameterModifier(parameterModifier => parameterModifier.User = "postgres");
	}

	[UsedImplicitly]
	public sealed class PostgreSqlDefaultConfiguration(PostgreSqlDefaultFixture fixture)
		: PostgreSqlContainerTest(fixture), IClassFixture<PostgreSqlDefaultFixture>;

	[UsedImplicitly]
	public sealed class PostgreSqlWaitForDatabaseConfiguration(PostgreSqlWaitForDatabaseFixture fixture)
		: PostgreSqlContainerTest(fixture), IClassFixture<PostgreSqlWaitForDatabaseFixture>;

	[UsedImplicitly]
	public sealed class PostgreSqlSslRequireConfiguration(PostgreSqlSslRequireFixture fixture)
		: PostgreSqlContainerTest(fixture), IClassFixture<PostgreSqlSslRequireFixture>;

	[UsedImplicitly]
	public sealed class PostgreSqlSslVerifyCaConfiguration(PostgreSqlSslVerifyCaFixture fixture)
		: PostgreSqlContainerTest(fixture), IClassFixture<PostgreSqlSslVerifyCaFixture>;

	[UsedImplicitly]
	public sealed class PostgreSqlSslVerifyFullConfiguration(PostgreSqlSslVerifyFullFixture fixture)
		: PostgreSqlContainerTest(fixture), IClassFixture<PostgreSqlSslVerifyFullFixture>;

	[UsedImplicitly]
	public sealed class PostgreSqlSslAlpineConfiguration(PostgreSqlSslAlpineFixture fixture)
		: PostgreSqlContainerTest(fixture), IClassFixture<PostgreSqlSslAlpineFixture>;

	[UsedImplicitly]
	public sealed class PostgreSqlSslNonRootConfiguration(PostgreSqlSslNonRootFixture fixture)
		: PostgreSqlContainerTest(fixture), IClassFixture<PostgreSqlSslNonRootFixture>;
}
