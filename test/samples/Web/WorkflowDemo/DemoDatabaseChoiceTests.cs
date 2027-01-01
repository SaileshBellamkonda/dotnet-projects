// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Berth.Builders;

using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.FileProviders;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The demo's start-up rules, none of which needs a container engine: the real container is never built here.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoDatabaseChoiceTests
{
	private const string CONNECTION_STRING = "Host=db.example.invalid;Database=demo;Username=demo;Password=secret";

	[Theory]
	[InlineData("Production")]
	[InlineData("Staging")]
	public async Task BuildApiApp_OutsideDevelopment_RefusesBeforeAnyDatabaseIsTouched(string environment)
	{
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			static (_, _) => throw new InvalidOperationException("No database may be asked."));

		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(
			() => Program.BuildApiAppAsync([$"--environment={environment}"], seams, TestContext.Current.CancellationToken));

		Assert.Contains("Development", exception.Message, StringComparison.Ordinal);
		Assert.Contains(environment, exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Demo:Api:Url", "http://0.0.0.0:5280")]
	[InlineData("Demo:Ui:Url", "http://demo.example.invalid:5281")]
	[InlineData("Demo:Api:Url", "not an address")]
	[InlineData("Demo:Api:Url", "http://loopback:5280")]
	[InlineData("Demo:Ui:Url", "http://user@localhost:5281")]
	[InlineData("Demo:Api:Url", "http://localhost/;http://0.0.0.0:5280")]
	[InlineData("Demo:Api:Url", "http://localhost:5280/path")]
	[InlineData("Demo:Api:Url", "http://localhost:5280/?next=1")]
	[InlineData("Demo:Ui:Url", "http://localhost:5281/#top")]
	[InlineData("Demo:Api:Url", "http://localhost.:5280")]
	[InlineData("Demo:Api:Url", "https://localhost:5280")]
	[InlineData("Demo:Api:Url", "http://0177.0.0.1:5280")]
	public async Task BuildApiApp_WithAnAddressThatIsNotLoopback_Refuses(string key, string value)
	{
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			static (_, _) => Task.CompletedTask);

		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(
			() => Program.BuildApiAppAsync(["--environment=Development", $"--{key}={value}"], seams, TestContext.Current.CancellationToken));

		Assert.Contains(key, exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Kestrel:Endpoints:Any:Url", "http://0.0.0.0:5280")]
	[InlineData("Kestrel:Endpoints:Local:Url", "http://localhost:5280")]
	public async Task BuildApiApp_WithAKestrelEndpoint_Refuses(string key, string value)
	{
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			static (_, _) => Task.CompletedTask);

		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(
			() => Program.BuildApiAppAsync(["--environment=Development", $"--{key}={value}"], seams, TestContext.Current.CancellationToken));

		Assert.Contains("Kestrel:Endpoints", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, null, "http://localhost:5280", "http://localhost:5281")]
	[InlineData("http://127.0.0.1:0", "http://127.0.0.1:0", "http://127.0.0.1:0", "http://127.0.0.1:0")]
	[InlineData("http://LocalHost:5280", "http://127.0.0.1:5281/", "http://localhost:5280", "http://127.0.0.1:5281")]
	[InlineData("http://[::1]:5280", "http://127.0.0.2:5281", "http://[::1]:5280", "http://127.0.0.2:5281")]
	public void Read_WithAPlainLoopbackAddress_KeepsItAsTheAuthorityAlone(string? apiAddress, string? uiAddress, string expectedApi, string expectedUi)
	{
		Dictionary<string, string?> settings = [];
		if (apiAddress is not null)
		{
			settings[DemoOptions.API_URL_KEY] = apiAddress;
		}

		if (uiAddress is not null)
		{
			settings[DemoOptions.UI_URL_KEY] = uiAddress;
		}

		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

		DemoOptions options = DemoOptions.Read(configuration, new DevelopmentEnvironment());

		Assert.Equal(expectedApi, options.ApiUrl);
		Assert.Equal(expectedUi, options.UiUrl);
	}

	[Theory]
	[InlineData(null, false)]
	[InlineData("", false)]
	[InlineData("postgresql", false)]
	[InlineData("InMemory", true)]
	[InlineData("inmemory", true)]
	public void Read_TakesTheStore_AndPostgreSqlWithoutOne(string? store, bool inMemory)
	{
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { [DemoOptions.STORE_KEY] = store })
			.Build();

		DemoOptions options = DemoOptions.Read(configuration, new DevelopmentEnvironment());

		Assert.Equal(inMemory ? DemoStore.InMemory : DemoStore.PostgreSql, options.Store);
	}

	[Theory]
	[InlineData("Sqlite")]
	[InlineData("1")]
	public async Task BuildApiApp_WithAnUnknownStore_RefusesBeforeAnyDatabaseIsTouched(string store)
	{
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			static (_, _) => throw new InvalidOperationException("No database may be asked."));

		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(
			() => Program.BuildApiAppAsync(["--environment=Development", $"--{DemoOptions.STORE_KEY}={store}"], seams, TestContext.Current.CancellationToken));

		Assert.Contains(DemoOptions.STORE_KEY, exception.Message, StringComparison.Ordinal);
		Assert.Contains("InMemory", exception.Message, StringComparison.Ordinal);
	}

	// The connection string would be ignored, and the person who set it would think the data is kept.
	[Fact]
	public async Task BuildApiApp_WithTheInMemoryStoreAndAConnectionString_Refuses()
	{
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			static (_, _) => throw new InvalidOperationException("No database may be asked."));

		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(() => Program.BuildApiAppAsync(
			["--environment=Development", $"--{DemoOptions.STORE_KEY}=InMemory", $"--{DemoOptions.CONNECTION_STRING_KEY}={CONNECTION_STRING}"],
			seams,
			TestContext.Current.CancellationToken));

		Assert.Contains(DemoOptions.STORE_KEY, exception.Message, StringComparison.Ordinal);
		Assert.Contains(DemoOptions.CONNECTION_STRING_KEY, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task OpenAsync_WithAConnectionString_UsesItAndStartsNoContainer()
	{
		string? asked = null;
		DemoDatabaseSeams seams = new(
			static _ => throw new InvalidOperationException("No container may be started."),
			(connectionString, _) =>
			{
				asked = connectionString;
				return Task.CompletedTask;
			});

		DemoDatabase database = await DemoDatabase.OpenAsync(CONNECTION_STRING, seams, TestContext.Current.CancellationToken);
		// Nothing to remove: the database is not the demo's own.
		await database.DisposeAsync();

		Assert.Equal(CONNECTION_STRING, database.ConnectionString);
		Assert.Equal(CONNECTION_STRING, asked);
		Assert.False(database.IsContainer);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The database under test disposes the container, which the test asserts.")]
	public async Task OpenAsync_WithoutAConnectionString_StartsAContainerAndRemovesItAtTheEnd(string? connectionString)
	{
		FakeContainer container = new();
		DemoDatabaseSeams seams = new(
			_ => Task.FromResult(new DemoContainer("Host=container", container)),
			static (_, _) => throw new InvalidOperationException("The demo made this schema itself."));

		DemoDatabase database = await DemoDatabase.OpenAsync(connectionString, seams, TestContext.Current.CancellationToken);

		Assert.True(database.IsContainer);
		Assert.Equal("Host=container", database.ConnectionString);
		Assert.False(container.IsDisposed);

		await database.DisposeAsync();

		Assert.True(container.IsDisposed);
	}

	[Fact]
	public async Task OpenAsync_WithoutAnEngine_NamesBothWaysOut()
	{
		DemoDatabaseSeams seams = new(
			static _ => Task.FromException<DemoContainer>(new DockerUnavailableException("Docker is either not running or misconfigured.")),
			static (_, _) => Task.CompletedTask);

		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(
			() => DemoDatabase.OpenAsync(null, seams, TestContext.Current.CancellationToken));

		Assert.Contains("container engine", exception.Message, StringComparison.Ordinal);
		Assert.Contains("Demo:PostgreSql:ConnectionString", exception.Message, StringComparison.Ordinal);
		Assert.Contains("docs/guide/database-setup.md", exception.Message, StringComparison.Ordinal);
		Assert.IsType<DockerUnavailableException>(exception.InnerException);
	}

	[Fact]
	public async Task OpenAsync_WhenTheEngineAnswersButTheContainerFails_DoesNotCallItAMissingEngine()
	{
		DemoDatabaseSeams seams = new(
			static _ => Task.FromException<DemoContainer>(new TimeoutException("the image could not be pulled")),
			static (_, _) => Task.CompletedTask);

		await Assert.ThrowsAsync<TimeoutException>(() => DemoDatabase.OpenAsync(null, seams, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task VerifySchemaAsync_WithAServerThatDoesNotAnswer_SaysSoWithoutThePassword()
	{
		// Nothing listens on port 1 of the loopback address, so the connection is refused at once.
		DemoStartupException exception = await Assert.ThrowsAsync<DemoStartupException>(
			() => DemoPostgreSql.VerifySchemaAsync("Host=127.0.0.1;Port=1;Username=demo;Password=very-secret;Timeout=5", TestContext.Current.CancellationToken));

		Assert.Contains("Demo:PostgreSql:ConnectionString", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("very-secret", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TheSchemaScripts_AreBesideTheDemo()
	{
		Assert.All(DemoPostgreSql.SchemaScripts, static script => Assert.True(File.Exists(script), script));
		string[] scripts = [.. DemoPostgreSql.SchemaScripts.Select(static script => Path.GetRelativePath(Path.Combine(AppContext.BaseDirectory, "database"), script).Replace('\\', '/'))];
		Assert.Equal(["core", "workflow", "dashboards"], scripts.Select(static script => script.Split('/')[0]).Distinct());
		Assert.Contains("core/00001-baseline.pgsql", scripts);
		Assert.Contains("workflow/00001-baseline.pgsql", scripts);
		Assert.Contains("dashboards/00001-baseline.pgsql", scripts);
	}

	private sealed class DevelopmentEnvironment : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = Environments.Development;

		public string ApplicationName { get; set; } = "Demo";

		public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}

	private sealed class FakeContainer : IAsyncDisposable
	{
		public bool IsDisposed { get; private set; }

		public ValueTask DisposeAsync()
		{
			IsDisposed = true;
			return ValueTask.CompletedTask;
		}
	}
}
