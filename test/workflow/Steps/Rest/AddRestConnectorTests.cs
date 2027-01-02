// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Workflow.Steps.Rest.Internal;

using static GoldBull.Workflow.Steps.Rest.Definitions;

namespace GoldBull.Workflow.Steps.Rest;

// A built-in connector is added from code, from an object or an embedded resource. A bad or repeated one stops the start.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AddRestConnectorTests
{
	private static readonly System.Reflection.Assembly _assembly = typeof(AddRestConnectorTests).Assembly;

	[Fact]
	public async Task StartAsync_ResourceConnector_LogsNameVersionAndHash()
	{
		ServiceCollection services = Connected();
		RecordingLogger logger = new();
		services.AddSingleton<ILogger<RestConnectorStartupLog>>(logger);
		WorkflowWorkerBuilder builder = new(services);

		Assert.Same(builder, builder.AddRestConnector(_assembly, RESOURCE));
		await StartAsync(services);

		Stream resource = _assembly.GetManifestResourceStream(RESOURCE)!;
		await using ConfiguredAsyncDisposable resourceRelease = resource.ConfigureAwait(true);
		string hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(resource, TestContext.Current.CancellationToken));
		string line = Assert.Single(logger.Lines);
		Assert.Contains("crm", line, StringComparison.Ordinal);
		Assert.Contains("2", line, StringComparison.Ordinal);
		Assert.Contains(hash, line, StringComparison.Ordinal);
	}

	[Fact]
	public async Task StartAsync_TwoConnectorsAndNoLogger_Starts()
	{
		ServiceCollection services = Connected();
		WorkflowWorkerBuilder builder = new(services);

		builder.AddRestConnector(_assembly, RESOURCE).AddRestConnector(Load(ValidText()) with { Version = 3 });
		await StartAsync(services);

		Assert.Single(services, service => service.ImplementationType == typeof(RestConnectorStartupLog));
		Assert.Equal([2, 3], Registrations(services).Select(registration => registration.Definition.Version));
	}

	[Fact]
	public void AddRestConnector_Object_IsCopied()
	{
		ServiceCollection services = [];
		Dictionary<string, RestOperationDefinition> operations = new() { ["get"] = new RestOperationDefinition { Method = "GET", Path = "v1" } };
		RestConnectorDefinition definition = new() { Format = 1, Name = "a", Version = 1, ConnectionType = "http", Operations = operations };

		new WorkflowWorkerBuilder(services).AddRestConnector(definition);
		operations.Clear();

		Assert.Single(Assert.Single(Registrations(services)).Definition.Operations);
	}

	[Fact]
	public void AddRestConnector_InvalidObject_Throws()
	{
		RestConnectorDefinition definition = Load(ValidText()) with { ConnectionType = "tcp" };

		RestConnectorDefinitionException refusal = Assert.Throws<RestConnectorDefinitionException>(() => new WorkflowWorkerBuilder(new ServiceCollection()).AddRestConnector(definition));

		Assert.Equal("connectionType", refusal.Member);
	}

	[Fact]
	public void AddWorkflowWorker_BrokenResource_Throws()
	{
		ServiceCollection services = [];

		RestConnectorDefinitionException refusal = Assert.Throws<RestConnectorDefinitionException>(
			() => services.AddWorkflowWorker(worker => worker.AddRestConnector(_assembly, "GoldBull.Workflow.Steps.Rest.Definitions.broken.json")));

		Assert.Equal("owner", refusal.Member);
	}

	[Fact]
	public void AddRestConnector_MissingResource_ThrowsNamingIt()
	{
		RestConnectorDefinitionException refusal = Assert.Throws<RestConnectorDefinitionException>(
			() => new WorkflowWorkerBuilder(new ServiceCollection()).AddRestConnector(_assembly, "nothing.json"));

		Assert.Contains("nothing.json", refusal.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddRestConnector_SameNameAndVersionTwice_Throws()
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());
		builder.AddRestConnector(_assembly, RESOURCE);

		RestConnectorDefinitionException refusal = Assert.Throws<RestConnectorDefinitionException>(() => builder.AddRestConnector(Load(ValidText())));

		Assert.Contains("crm", refusal.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddRestConnector_SameConnectorOnAnotherBuilder_IsAccepted()
	{
		ServiceCollection services = [];

		new WorkflowWorkerBuilder(services).AddRestConnector(_assembly, RESOURCE);
		new WorkflowWorkerBuilder(services).AddRestConnector(_assembly, RESOURCE);

		Assert.Equal(2, Registrations(services).Count);
	}

	[Fact]
	public void AddRestConnector_NullArguments_Throw()
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());

		Assert.Throws<ArgumentNullException>(() => WorkflowStepsRestWorkerBuilderExtensions.AddRestConnector(null!, Load(ValidText())));
		Assert.Throws<ArgumentNullException>(() => builder.AddRestConnector(null!));
		Assert.Throws<ArgumentNullException>(() => builder.AddRestConnector((System.Reflection.Assembly)null!, RESOURCE));
		Assert.Throws<ArgumentException>(() => builder.AddRestConnector(_assembly, " "));
	}

	[Fact]
	public async Task StartAsync_WithoutTheConnectionServices_Fails()
	{
		ServiceCollection services = [];
		new WorkflowWorkerBuilder(services).AddRestConnector(_assembly, RESOURCE);

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => StartAsync(services)).ConfigureAwait(true);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddRestConnector_UnderAnotherKey_IsAccepted()
	{
		ServiceCollection services = [];
		WorkflowWorkerBuilder builder = new(services);

		builder.AddRestConnector(_assembly, RESOURCE).AddRestConnector(_assembly, RESOURCE, "orders").AddRestConnector(_assembly, RESOURCE, "billing");

		Assert.Equal(3, Registrations(services).Count);
		Assert.Throws<RestConnectorDefinitionException>(() => builder.AddRestConnector(_assembly, RESOURCE, "orders"));
	}

	[Fact]
	public void AddRestConnector_StepNameOverTheRegistryLimit_ThrowsNamingTheOperation()
	{
		WorkflowWorkerBuilder builder = new(new ServiceCollection());

		RestConnectorDefinitionException refusal = Assert.Throws<RestConnectorDefinitionException>(
			() => builder.AddRestConnector(_assembly, RESOURCE, new string('k', 250)));

		Assert.Contains("crm", refusal.Message, StringComparison.Ordinal);
		Assert.Contains("list-customers", refusal.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddRestConnector_SchemaTheCatalogueCannotHold_ThrowsNamingTheOperation()
	{
		string schema = string.Concat(Enumerable.Repeat("""{"type":"object","properties":{"a":""", 30)) + "{}" + string.Concat(Enumerable.Repeat("}}", 30));
		RestConnectorDefinition definition = Connector("deep", 1, new RestOperationDefinition { Method = "GET", Path = "v1", Input = System.Text.Json.JsonElement.Parse(schema) });

		RestConnectorDefinitionException refusal = Assert.Throws<RestConnectorDefinitionException>(
			() => new WorkflowWorkerBuilder(new ServiceCollection()).AddRestConnector(definition));

		Assert.Contains("deep", refusal.Message, StringComparison.Ordinal);
		Assert.Contains("o0", refusal.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AddRestConnector_MoreStepsThanOneWorkerPublishes_Throws()
	{
		ServiceCollection services = [];
		WorkflowWorkerBuilder builder = new(services);
		builder.AddRestConnector(Connector("many", 1000, new RestOperationDefinition { Method = "GET", Path = "v1" }));

		RestConnectorDefinitionException refusal = Assert.Throws<RestConnectorDefinitionException>(
			() => builder.AddRestConnector(Connector("onemore", 1, new RestOperationDefinition { Method = "GET", Path = "v1" })));

		Assert.Contains("onemore", refusal.Message, StringComparison.Ordinal);
		Assert.Single(Registrations(services));
	}

	[Fact]
	public void AddRestConnector_MoreSchemaBytesThanOneWorkerPublishes_Throws()
	{
		System.Text.Json.JsonElement schema = System.Text.Json.JsonElement.Parse($$"""{"type":"object","description":"{{new string('d', 60_000)}}"}""");
		RestOperationDefinition operation = new() { Method = "GET", Path = "v1", Input = schema };
		WorkflowWorkerBuilder builder = new(new ServiceCollection());
		builder.AddRestConnector(Connector("large", 16, operation));
		builder.AddRestConnector(Connector("larger", 16, operation));

		RestConnectorDefinitionException refusal = Assert.Throws<RestConnectorDefinitionException>(() => builder.AddRestConnector(Connector("last", 4, operation)));

		Assert.Contains("last", refusal.Message, StringComparison.Ordinal);
	}

	private static RestConnectorDefinition Connector(string name, int operations, RestOperationDefinition operation) => new()
	{
		Format = 1,
		Name = name,
		Version = 1,
		ConnectionType = "http",
		Operations = Enumerable.Range(0, operations).ToDictionary(index => $"o{index}", _ => operation),
	};

	private static ServiceCollection Connected()
	{
		ServiceCollection services = [];
		services.AddConnections(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
		return services;
	}

	private static List<RestConnectorRegistration> Registrations(ServiceCollection services)
		=> [.. services.Where(service => service.ServiceType == typeof(RestConnectorRegistration)).Select(service => (RestConnectorRegistration)service.ImplementationInstance!)];

	private static async Task StartAsync(ServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable providerRelease = provider.ConfigureAwait(true);
		foreach (IHostedService service in provider.GetServices<IHostedService>())
		{
			await service.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			await service.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	private sealed class RecordingLogger : ILogger<RestConnectorStartupLog>
	{
		internal List<string> Lines { get; } = [];

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Lines.Add(formatter(state, exception));
	}
}
