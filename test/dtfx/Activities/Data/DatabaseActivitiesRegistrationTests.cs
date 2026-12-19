// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------


using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.DTFx.Activities.Data;

/// <summary>
/// Tests of the worker registration of the database activities, including a run of the registered activities from a JSON argument array to a JSON response, as the worker does it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DatabaseActivitiesRegistrationTests : IDisposable
{
	private const string TENANT_KEY = "TenantA";

	private readonly string _providerName = "fake-" + Guid.NewGuid().ToString("N");

	private readonly CapturingDbProviderFactory _factory = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="DatabaseActivitiesRegistrationTests"/> class and registers the capturing provider.
	/// </summary>
	public DatabaseActivitiesRegistrationTests() => DbProviderFactories.RegisterFactory(_providerName, _factory);

	/// <inheritdoc/>
	public void Dispose() => DbProviderFactories.UnregisterFactory(_providerName);

	/// <summary>
	/// Verifies that the three database activities are registered under their names and versions.
	/// </summary>
	[Fact]
	public void AddDatabaseActivities_WithoutAServiceKey_RegistersTheThreeActivities()
	{
		// Arrange
		RecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		IDurableTaskWorkerBuilder result = builder.AddDatabaseActivities();

		// Assert
		Assert.Same(builder, result);
		Assert.Equal(
			["Database/NonQuery|V2", "Database/Query|V2", "Database/Scalar|V2"],
			builder.Activities.Select(static activity => $"{activity.Name}|{activity.Version}").Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a service key becomes the prefix of every activity name, so several databases can be registered side by side.
	/// </summary>
	[Fact]
	public void AddDatabaseActivities_WithAServiceKey_PrefixesTheActivityNames()
	{
		// Arrange
		RecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		_ = builder.AddDatabaseActivities(TENANT_KEY);

		// Assert
		Assert.Equal(
			["TenantA/Database/NonQuery|V2", "TenantA/Database/Query|V2", "TenantA/Database/Scalar|V2"],
			builder.Activities.Select(static activity => $"{activity.Name}|{activity.Version}").Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a blank service key is treated as no service key.
	/// </summary>
	/// <param name="serviceKey">The blank service key.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddDatabaseActivities_WithABlankServiceKey_RegistersAnUnkeyedService(string serviceKey)
	{
		// Arrange
		ServiceCollection services = [];

		// Act
		_ = new RecordingWorkerBuilder(services).AddDatabaseActivities(serviceKey);

		// Assert
		Assert.Contains(services, static descriptor => descriptor.ServiceType == typeof(IDatabaseActivities) && !descriptor.IsKeyedService);
	}

	/// <summary>
	/// Verifies that registering on a missing builder is rejected.
	/// </summary>
	[Fact]
	public void AddDatabaseActivities_WithoutABuilder_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => DTFxActivitiesDataDurableTaskWorkerBuilderExtensions.AddDatabaseActivities(null!));
	}

	/// <summary>
	/// Verifies that the registered non-query activity runs from the JSON an orchestration writes, hands the provider a UTC date for date-shaped text, and answers with the response of the golden file.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task RegisteredNonQueryActivity_RunFromJson_AnswersWithTheGoldenResponse()
	{
		// Arrange
		_factory.RowsAffected = 7;
		RecordingWorkerBuilder builder = new(Configure(new ServiceCollection(), key: null));
		_ = builder.AddDatabaseActivities();
		using ServiceProvider provider = builder.Services.BuildServiceProvider();
		TaskActivity activity = builder.Activities.Single(static registered => registered.Name == "Database/NonQuery").Factory(provider);
		string input = WireGolden.Serialize<object?[]>(["DELETE FROM jobs WHERE created < @cutoff", new Dictionary<string, object?> { ["cutoff"] = "2026-01-01T00:00:00Z" }, CommandType.Text]);

		// Act
		string output = await activity.RunAsync(NewContext(), input);

		// Assert
		WireGolden.AssertTextMatches(output, "DatabaseNonQueryResponse");
		ActivityResponse<int> response = new TypelessJsonDataConverter().Deserialize<ActivityResponse<int>>(output);
		Assert.Equal(7, response.Data);
		DateTime cutoff = Assert.IsType<DateTime>(Assert.Single(_factory.Commands).Parameter("cutoff").Value);
		Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), cutoff);
		Assert.Equal(DateTimeKind.Utc, cutoff.Kind);
	}

	/// <summary>
	/// Verifies that the activities registered under a service key resolve the options registered under that name.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task RegisteredScalarActivity_WithAServiceKey_UsesTheNamedOptions()
	{
		// Arrange
		_factory.ScalarResult = 42L;
		RecordingWorkerBuilder builder = new(Configure(new ServiceCollection(), TENANT_KEY));
		_ = builder.AddDatabaseActivities(TENANT_KEY);
		using ServiceProvider provider = builder.Services.BuildServiceProvider();
		TaskActivity activity = builder.Activities.Single(static registered => registered.Name == "TenantA/Database/Scalar").Factory(provider);
		string input = WireGolden.Serialize<object?[]>(["SELECT count(*) FROM jobs", null, CommandType.Text]);

		// Act
		string output = await activity.RunAsync(NewContext(), input);

		// Assert
		WireGolden.AssertTextMatches(output, "DatabaseScalarResponse");
		Assert.Equal("SELECT count(*) FROM jobs", Assert.Single(_factory.Commands).CommandText);
	}

	/// <summary>
	/// Verifies that the registered query activity answers with exactly the JSON of the golden file: rows with text, number, boolean, date and null columns.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task RegisteredQueryActivity_RunFromJson_AnswersWithTheGoldenResponse()
	{
		// Arrange
		_factory.ResultColumns = ["id", "name", "active", "created", "score", "note"];
		_factory.ResultRows =
		[
			[1L, "alpha", true, new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc), 9.5, DBNull.Value],
			[2L, "beta", false, new DateTime(2026, 2, 3, 0, 0, 0, DateTimeKind.Utc), DBNull.Value, "second row"],
		];
		RecordingWorkerBuilder builder = new(Configure(new ServiceCollection(), key: null));
		_ = builder.AddDatabaseActivities();
		using ServiceProvider provider = builder.Services.BuildServiceProvider();
		TaskActivity activity = builder.Activities.Single(static registered => registered.Name == "Database/Query").Factory(provider);
		string input = WireGolden.Serialize<object?[]>(["SELECT id, name, active, created, score, note FROM jobs", null, CommandType.Text]);

		// Act
		string output = await activity.RunAsync(NewContext(), input);

		// Assert
		WireGolden.AssertTextMatches(output, "DatabaseQueryResponse");
	}

	/// <summary>
	/// Verifies that the argument array of the golden file, as an earlier release stored it, still runs on the registered query activity and reaches the provider with the intended types.
	/// </summary>
	/// <returns>A task that completes when the test has finished.</returns>
	[Fact]
	public async Task RegisteredQueryActivity_RunFromTheArgumentsGolden_HandsTheProviderTheStoredValues()
	{
		// Arrange
		string input = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Goldens", "DatabaseActivityArguments.json"), TestContext.Current.CancellationToken);
		RecordingWorkerBuilder builder = new(Configure(new ServiceCollection(), key: null));
		_ = builder.AddDatabaseActivities();
		using ServiceProvider provider = builder.Services.BuildServiceProvider();
		TaskActivity activity = builder.Activities.Single(static registered => registered.Name == "Database/Query").Factory(provider);

		// Act
		string output = await activity.RunAsync(NewContext(), input);

		// Assert
		ActivityResponse<JArray> response = new TypelessJsonDataConverter().Deserialize<ActivityResponse<JArray>>(output);
		Assert.Equal(ActivityCode.Success, response.Code);
		CapturingDbCommand command = Assert.Single(_factory.Commands);
		Assert.Equal("SELECT * FROM jobs WHERE status = @status AND created >= @since AND id = ANY(@ids)", command.CommandText);
		Assert.Equal(CommandType.Text, command.CommandType);
		Assert.Equal("Active", command.Parameter("status").Value);
		Assert.Equal(new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc), Assert.IsType<DateTime>(command.Parameter("since").Value));
		Assert.Equal([1L, 2L, 3L], Assert.IsType<List<long>>(command.Parameter("ids").Value));
		Assert.Equal(100L, command.Parameter("limit").Value);
		Assert.Equal(false, command.Parameter("archived").Value);
		Assert.Equal(DBNull.Value, command.Parameter("note").Value);
	}

	private static TaskContext NewContext() => new(new OrchestrationInstance { InstanceId = "instance-1", ExecutionId = "execution-1" });

	private ServiceCollection Configure(ServiceCollection services, string? key)
	{
		_ = services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
		void Apply(DatabaseOptions options)
		{
			options.ConnectionString = "Fake";
			options.ProviderName = _providerName;
		}

		if (key is null)
		{
			_ = services.Configure<DatabaseOptions>(Apply);
		}
		else
		{
			_ = services.Configure<DatabaseOptions>(key, Apply);
		}

		return services;
	}
}
