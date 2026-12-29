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
		ServiceCollection services = new();
		RecordingLogger logger = new();
		services.AddSingleton<ILogger<RestConnectorStartupLog>>(logger);
		WorkflowWorkerBuilder builder = new(services);

		Assert.Same(builder, builder.AddRestConnector(_assembly, RESOURCE));
		await StartAsync(services);

		using Stream resource = _assembly.GetManifestResourceStream(RESOURCE)!;
		string hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(resource, TestContext.Current.CancellationToken));
		string line = Assert.Single(logger.Lines);
		Assert.Contains("crm", line, StringComparison.Ordinal);
		Assert.Contains("2", line, StringComparison.Ordinal);
		Assert.Contains(hash, line, StringComparison.Ordinal);
	}

	[Fact]
	public async Task StartAsync_TwoConnectorsAndNoLogger_Starts()
	{
		ServiceCollection services = new();
		WorkflowWorkerBuilder builder = new(services);

		builder.AddRestConnector(_assembly, RESOURCE).AddRestConnector(Load(ValidText()) with { Version = 3 });
		await StartAsync(services);

		Assert.Single(services, service => service.ServiceType == typeof(IHostedService));
		Assert.Equal([2, 3], Registrations(services).Select(registration => registration.Definition.Version));
	}

	[Fact]
	public void AddRestConnector_Object_IsCopied()
	{
		ServiceCollection services = new();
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
		ServiceCollection services = new();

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
		ServiceCollection services = new();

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
		Assert.Throws<ArgumentNullException>(() => builder.AddRestConnector(null!, RESOURCE));
		Assert.Throws<ArgumentException>(() => builder.AddRestConnector(_assembly, " "));
	}

	private static List<RestConnectorRegistration> Registrations(ServiceCollection services)
		=> [.. services.Where(service => service.ServiceType == typeof(RestConnectorRegistration)).Select(service => (RestConnectorRegistration)service.ImplementationInstance!)];

	private static async Task StartAsync(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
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
