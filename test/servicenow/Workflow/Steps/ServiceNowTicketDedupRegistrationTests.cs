// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Internal;

namespace GoldBull.ServiceNow.Workflow.Steps;

/// <summary>
/// Verifies <c>AddITSMServiceNowTicketDedupSteps</c>: what it registers, under which keys and names, how it treats a registration the host
/// made first, what it passes on to the Table API client, and that it can be combined with the Table API steps on the same client.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTicketDedupRegistrationTests
{
	private const string RULE = """{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}""";

	private static readonly string[] _unkeyedNames = [ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME, ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME];

	private static int Count(IServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(d => d.ServiceType == serviceType && (key is null ? !d.IsKeyedService : d.IsKeyedService && Equals(d.ServiceKey, key)));

	private static ServiceCollection CreateServices()
	{
		ServiceCollection services = new();
		services.AddHttpClient();
		return services;
	}

	private static TicketDuplicateFindRequestV1 FindRequest()
		=> new("incident", ["Service Desk"], TicketComparisonRules.Parse(RULE));

	// The types of the handlers an HTTP client of this name gets, outermost first.
	private static List<string> PipelineOf(IServiceProvider provider, string httpClientName)
	{
		List<string> handlers = [];
		for (HttpMessageHandler? handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(httpClientName); handler is not null; handler = (handler as DelegatingHandler)?.InnerHandler)
		{
			handlers.Add(handler.GetType().Name);
		}

		return handlers;
	}

	#region Unkeyed and keyed

	/// <summary>
	/// Verifies that the default registration resolves the ServiceNow implementation as a transient service, and nothing keyed.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_Default_ResolvesTheServiceNowSteps()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps());
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		ITicketDedupSteps first = provider.GetRequiredService<ITicketDedupSteps>();
		ITicketDedupSteps second = provider.GetRequiredService<ITicketDedupSteps>();

		// Assert
		Assert.IsType<ServiceNowTicketDedupSteps>(first);
		Assert.IsAssignableFrom<TicketDedupStepsBase>(first);
		Assert.NotSame(first, second);
		Assert.Equal(ServiceLifetime.Transient, Assert.Single(services, d => d.ServiceType == typeof(ITicketDedupSteps)).Lifetime);
		Assert.Null(provider.GetKeyedService<ITicketDedupSteps>("prod"));
	}

	/// <summary>
	/// Verifies that a service key registers a keyed service only, so several ServiceNow instances can live side by side.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithAServiceKey_RegistersAKeyedServiceOnly()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		services.AddWorkflowWorker(builder => builder
			.AddITSMServiceNowTicketDedupSteps("prod", tableApiClientServiceKey: "snow-prod")
			.AddITSMServiceNowTicketDedupSteps("test", tableApiClientServiceKey: "snow-test"));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		ITicketDedupSteps prod = provider.GetRequiredKeyedService<ITicketDedupSteps>("prod");
		ITicketDedupSteps test = provider.GetRequiredKeyedService<ITicketDedupSteps>("test");

		// Assert
		Assert.IsType<ServiceNowTicketDedupSteps>(prod);
		Assert.IsType<ServiceNowTicketDedupSteps>(test);
		Assert.NotSame(prod, test);
		Assert.Null(provider.GetService<ITicketDedupSteps>());
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "snow-prod"));
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "snow-test"));
		Assert.Equal(0, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
	}

	/// <summary>
	/// Verifies that an instance with a service key and no client key gets a client of its own, named after the instance, for each of the three registrations: two instances never
	/// share one client, whose second HTTP client name and settings would be ignored.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowSteps_WithAServiceKeyAndNoClientKey_RegistersTheClientUnderTheServiceKey()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		services.AddWorkflowWorker(builder => builder
			.AddITSMServiceNowTicketDedupSteps("dedup", httpClientName: "dedup-http")
			.AddITSMServiceNowTableApiSteps("tables", httpClientName: "tables-http")
			.AddITSMServiceNowImportApiSteps("imports", httpClientName: "imports-http"));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		IServiceNowTableApiClient dedupClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>("dedup");
		IServiceNowTableApiClient tablesClient = provider.GetRequiredKeyedService<IServiceNowTableApiClient>("tables");
		IServiceNowImportApiClient importsClient = provider.GetRequiredKeyedService<IServiceNowImportApiClient>("imports");

		// Assert
		Assert.NotSame(dedupClient, tablesClient);
		Assert.NotNull(importsClient);
		Assert.Equal(0, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
		Assert.Equal(0, Count(services, typeof(IServiceNowImportApiClient), "ServiceNow"));
		Assert.IsType<ServiceNowTicketDedupSteps>(provider.GetRequiredKeyedService<ITicketDedupSteps>("dedup"));
	}

	/// <summary>
	/// Verifies that without a client key the Table API client is registered under the default key "ServiceNow".
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupSteps_WithoutAClientKey_UsesTheDefaultClientKey()
	{
		// Arrange
		ServiceCollection services = CreateServices();

		// Act
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps());

		// Assert
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
	}

	/// <summary>
	/// Verifies that a blank client key is treated as the default key, not registered as a blank key.
	/// </summary>
	/// <param name="clientKey">The blank client key.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddITSMServiceNowTicketDedupSteps_WithABlankClientKey_UsesTheDefaultClientKey(string clientKey)
	{
		// Arrange
		ServiceCollection services = CreateServices();

		// Act
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps(tableApiClientServiceKey: clientKey));

		// Assert
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
		Assert.Equal(0, Count(services, typeof(IServiceNowTableApiClient), clientKey));
	}

	/// <summary>
	/// Verifies that a null builder is rejected.
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupSteps_WithANullBuilder_Throws()
		=> Assert.Throws<ArgumentNullException>(() => WorkflowStepsServiceNowWorkerBuilderExtensions.AddITSMServiceNowTicketDedupSteps(null!));

	/// <summary>
	/// Verifies that registering the same steps twice adds no second service and no second client.
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupSteps_CalledTwice_AddsNoDuplicateServices()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		RecordingStepWorkerBuilder builder = new(services);

		// Act
		builder.AddITSMServiceNowTicketDedupSteps().AddITSMServiceNowTicketDedupSteps("prod").AddITSMServiceNowTicketDedupSteps().AddITSMServiceNowTicketDedupSteps("prod");

		// Assert
		Assert.Equal(1, Count(services, typeof(ITicketDedupSteps)));
		Assert.Equal(1, Count(services, typeof(ITicketDedupSteps), "prod"));
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
		Assert.Equal(4, builder.Steps.Count);
	}

	#endregion

	#region Step names

	/// <summary>
	/// Verifies that the two steps are registered under the contract's names and versions.
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupSteps_Default_RegistersTheFindAndResolveSteps()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		RecordingStepWorkerBuilder builder = new(services);

		// Act
		builder.AddITSMServiceNowTicketDedupSteps();

		// Assert
		Assert.Equal(2, builder.Steps.Count);
		Assert.Equivalent(_unkeyedNames, builder.Steps.Keys.Select(static key => key.Name), strict: false);
		Assert.Contains((ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME, ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_VERSION), builder.Steps.Keys);
		Assert.Contains((ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME, ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_VERSION), builder.Steps.Keys);
		Assert.Empty(builder.Workflows);
	}

	/// <summary>
	/// Verifies that a service key is the prefix of both step names, which is how a workflow routes a run to one ServiceNow instance.
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupSteps_WithAServiceKey_PrefixesTheStepNamesWithTheKey()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		RecordingStepWorkerBuilder builder = new(services);

		// Act
		builder.AddITSMServiceNowTicketDedupSteps("prod");

		// Assert
		Assert.Equivalent(_unkeyedNames.Select(static name => $"prod/{name}"), builder.Steps.Keys.Select(static key => key.Name), strict: false);
		Assert.All(builder.Steps.Keys, static key => Assert.Equal("V1", key.Version));
	}

	/// <summary>
	/// Verifies that the step factories resolve the service of their own registration: the unkeyed one without a key, the keyed one with it.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_StepFactories_ResolveTheMatchingService()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		RecordingStepWorkerBuilder builder = new(services);
		builder.AddITSMServiceNowTicketDedupSteps().AddITSMServiceNowTicketDedupSteps("prod");
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		List<StepDefinition> steps = [.. builder.Steps.Values.Select(factory => factory(provider))];

		// Assert
		Assert.Equal(4, steps.Count);
		Assert.All(steps, static step => Assert.IsType<MethodStep>(step));
	}

	/// <summary>
	/// Verifies that the step registration works on a real worker builder as well: the worker registration takes it, and its services resolve.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_OnTheRealWorkerBuilder_ChainsAndResolves()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		IWorkflowWorkerBuilder? returned = null;
		IWorkflowWorkerBuilder? given = null;
		services.AddWorkflowWorker(builder =>
		{
			given = builder;
			returned = builder.AddITSMServiceNowTicketDedupSteps("prod");
		});
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		ITicketDedupSteps steps = provider.GetRequiredKeyedService<ITicketDedupSteps>("prod");

		// Assert
		Assert.NotNull(given);
		Assert.Same(given, returned);
		Assert.IsType<ServiceNowTicketDedupSteps>(steps);
	}

	#endregion

	#region A registration the host made first

	/// <summary>
	/// Verifies that an <see cref="ITicketDedupSteps"/> the host registered first wins: the default registration does not replace it, and
	/// the annotated steps are still registered.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_AfterAnUnkeyedRegistration_KeepsTheHostsSteps()
	{
		// Arrange
		PreRegisteredSteps hostSteps = new();
		ServiceCollection services = CreateServices();
		services.AddSingleton<ITicketDedupSteps>(hostSteps);
		RecordingStepWorkerBuilder builder = new(services);

		// Act
		builder.AddITSMServiceNowTicketDedupSteps();
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Assert
		Assert.Same(hostSteps, provider.GetRequiredService<ITicketDedupSteps>());
		Assert.Equal(1, Count(services, typeof(ITicketDedupSteps)));
		Assert.Equal(2, builder.Steps.Count);
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
	}

	/// <summary>
	/// Verifies the same for a keyed registration, and that the unkeyed one of the same call is not affected by it.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_AfterAKeyedRegistration_KeepsTheHostsStepsForThatKeyOnly()
	{
		// Arrange
		PreRegisteredSteps hostSteps = new();
		ServiceCollection services = CreateServices();
		services.AddKeyedSingleton<ITicketDedupSteps>("prod", hostSteps);
		RecordingStepWorkerBuilder builder = new(services);

		// Act
		builder.AddITSMServiceNowTicketDedupSteps("prod").AddITSMServiceNowTicketDedupSteps("test");
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Assert
		Assert.Same(hostSteps, provider.GetRequiredKeyedService<ITicketDedupSteps>("prod"));
		Assert.IsType<ServiceNowTicketDedupSteps>(provider.GetRequiredKeyedService<ITicketDedupSteps>("test"));
		Assert.Equal(1, Count(services, typeof(ITicketDedupSteps), "prod"));
		Assert.Null(provider.GetService<ITicketDedupSteps>());
		Assert.Equal(4, builder.Steps.Count);
	}

	#endregion

	#region Optional services

	/// <summary>
	/// Verifies that the steps work when the host registers no logger for them: a failed query still fails the step, and nothing throws for the missing logger.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithoutALogger_StillRunsAndFailsTheStepNormally()
	{
		// Arrange
		using StubServiceNowHandler stub = new(_ => StubServiceNowHandler.Json(HttpStatusCode.NotFound, """{"error":{"message":"gone"},"status":"failure"}"""));
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps());
		services.AddSingleton<ILogger<ServiceNowTicketDedupSteps>>(static _ => null!);
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("HTTP 404", failure.Message, StringComparison.Ordinal);
		Assert.Single(stub.Requests);
	}

	/// <summary>
	/// Verifies that the steps create their instruments from a meter factory the host registered.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithAMeterFactory_CreatesTheInstrumentsFromIt()
	{
		// Arrange
		using TestMeterFactory meters = new();
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps());
		services.AddSingleton<IMeterFactory>(meters);
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, meters.Total("step.servicenow_ticket_dedup.query.runs"));
	}

	/// <summary>
	/// Verifies that the steps fall back to the shared infrastructure meter, and log nothing, when they are given neither a meter factory nor a
	/// logger. The container cannot show it: the HTTP client factory it needs registers a meter factory of its own, so the steps are built by hand over the registered client.
	/// </summary>
	[Fact]
	public async Task ServiceNowTicketDedupSteps_WithoutAMeterFactoryAndALogger_UsesTheSharedMeter()
	{
		// Arrange
		List<string> published = [];
		using MeterListener listener = new()
		{
			InstrumentPublished = (instrument, source) =>
			{
				if (ReferenceEquals(instrument.Meter, WorkflowInfrastructureMeter.Instance) && instrument.Name.StartsWith("step.servicenow_ticket_dedup.", StringComparison.Ordinal))
				{
					source.EnableMeasurementEvents(instrument);
				}
			},
		};
		listener.SetMeasurementEventCallback<long>((instrument, _, _, _) =>
		{
			lock (published)
			{
				published.Add(instrument.Name);
			}
		});
		listener.Start();

		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddServiceNowTableApiClient("ServiceNow");
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ServiceNowTicketDedupSteps steps = new(provider.GetRequiredKeyedService<IServiceNowTableApiClient>("ServiceNow"), JsonLogicEngine.Default, logger: null, meterFactory: null);

		// Act
		await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		lock (published)
		{
			Assert.Contains("step.servicenow_ticket_dedup.query.runs", published);
		}
	}

	#endregion

	#region What reaches the Table API client

	/// <summary>
	/// Verifies that the named HTTP client is the one the steps send through: a request goes to the client called <c>httpClientName</c>,
	/// not to one named after the service key.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithAnHttpClientName_SendsThroughThatClient()
	{
		// Arrange
		using StubServiceNowHandler named = new(_ => ServiceNowRows.Result());
		using StubServiceNowHandler byKey = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("snow-http", client => client.BaseAddress = new Uri("https://named.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => named);
		services.AddHttpClient("snow-key", client => client.BaseAddress = new Uri("https://by-key.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => byKey);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps(tableApiClientServiceKey: "snow-key", httpClientName: "snow-http"));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("named.service-now.com", Assert.Single(named.Requests).Uri.Host);
		Assert.Empty(byKey.Requests);
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "snow-key"));
	}

	/// <summary>
	/// Verifies that without an HTTP client name the client named after the service key is used.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithoutAnHttpClientName_SendsThroughTheClientNamedAfterTheKey()
	{
		// Arrange
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("snow-key", client => client.BaseAddress = new Uri("https://by-key.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps(tableApiClientServiceKey: "snow-key"));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("by-key.service-now.com", Assert.Single(stub.Requests).Uri.Host);
	}

	/// <summary>
	/// Verifies that the Refit settings reach the Table API client: a content serializer in them reads the answer.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithRefitSettings_UsesThemForTheClient()
	{
		// Arrange
		CountingContentSerializer serializer = new(new RefitSettings().ContentSerializer);
		RefitSettings settings = new() { ContentSerializer = serializer };
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result(ServiceNowRows.Ticket(1, "disk full")));
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps(settings: settings));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		TicketDuplicateFindResultV1 result = await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, Assert.Single(result.Groups).Fetched);
		Assert.True(serializer.Reads > 0);
	}

	/// <summary>
	/// Verifies that the default settings are used when none are passed: the same call reads the answer without a custom serializer.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_WithoutRefitSettings_ReadsTheAnswerWithTheDefaults()
	{
		// Arrange
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result(ServiceNowRows.Ticket(1, "disk full")));
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder.AddITSMServiceNowTicketDedupSteps());
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		TicketDuplicateFindResultV1 result = await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, Assert.Single(result.Groups).Fetched);
	}

	#endregion

	#region Combined with the Table API steps

	/// <summary>
	/// Verifies that registering the Table API steps and then the dedup steps on the same client key leaves one client, one transforming
	/// handler and one retry layer in the pipeline, and both step sets resolvable.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_AfterTheTableApiSteps_SharesOneClientAndOneHandler()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		RecordingStepWorkerBuilder recorder = new(services);
		recorder.AddITSMServiceNowTableApiSteps().AddITSMServiceNowTicketDedupSteps();
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		List<string> handlers = PipelineOf(provider, "ServiceNow");

		// Assert
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
		Assert.Equal(1, services.Count(static d => d.IsKeyedService && Equals(d.ServiceKey, "ServiceNow") && d.ServiceType.Name == "ServiceNowTransformingHandler"));
		Assert.Equal(1, handlers.Count(static name => name == "ServiceNowTransformingHandler"));
		Assert.Equal(1, handlers.Count(static name => name == "ResilienceHandler"));
		Assert.IsType<ServiceNowTicketDedupSteps>(provider.GetRequiredService<ITicketDedupSteps>());
		Assert.NotNull(provider.GetRequiredService<IServiceNowTableApiSteps>());
		Assert.Contains(recorder.Steps.Keys, static key => key.Name == ServiceNowWorkflowConstants.STEP_TICKET_FIND_DUPLICATES_NAME);
		Assert.Contains(recorder.Steps.Keys, static key => key.Name == ServiceNowWorkflowConstants.STEP_TICKET_RESOLVE_DUPLICATES_NAME);
		Assert.True(recorder.Steps.Count > _unkeyedNames.Length);
	}

	/// <summary>
	/// Verifies the other order, and that the dedup steps work through the shared client.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_BeforeTheTableApiSteps_ServesARequestOverTheSharedClient()
	{
		// Arrange
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddWorkflowWorker(builder => builder
			.AddITSMServiceNowTicketDedupSteps()
			.AddITSMServiceNowTableApiSteps());
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupSteps steps = provider.GetRequiredService<ITicketDedupSteps>();

		// Act
		TicketDuplicateFindResultV1 result = await steps.FindDuplicatesV1Async(FindRequest(), TestContext.Current.CancellationToken);
		List<string> handlers = PipelineOf(provider, "ServiceNow");

		// Assert
		Assert.Single(stub.Requests);
		Assert.Single(result.Groups);
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
		Assert.Equal(1, handlers.Count(static name => name == "ServiceNowTransformingHandler"));
		Assert.Equal(1, handlers.Count(static name => name == "ResilienceHandler"));
		Assert.NotNull(provider.GetRequiredService<IServiceNowTableApiSteps>());
	}

	/// <summary>
	/// Verifies that two different service keys over one Table API client key share the client and each resolve their own steps.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupSteps_AndTableApiStepsWithOwnKeysOnOneClientKey_ShareTheClient()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		services.AddWorkflowWorker(builder => builder
			.AddITSMServiceNowTableApiSteps("tables", tableApiClientServiceKey: "snow")
			.AddITSMServiceNowTicketDedupSteps("dedup", tableApiClientServiceKey: "snow"));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		IServiceNowTableApiSteps tables = provider.GetRequiredKeyedService<IServiceNowTableApiSteps>("tables");
		ITicketDedupSteps dedup = provider.GetRequiredKeyedService<ITicketDedupSteps>("dedup");

		// Assert
		Assert.NotNull(tables);
		Assert.IsType<ServiceNowTicketDedupSteps>(dedup);
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "snow"));
		Assert.Equal(1, PipelineOf(provider, "snow").Count(static name => name == "ResilienceHandler"));
	}

	#endregion

	/// <summary>
	/// A step implementation that a host registers before the ServiceNow one.
	/// </summary>
	private sealed class PreRegisteredSteps : ITicketDedupSteps
	{
		/// <inheritdoc/>
		public Task<TicketDuplicateFindResultV1> FindDuplicatesV1Async(TicketDuplicateFindRequestV1 request, CancellationToken cancellationToken = default)
			=> Task.FromResult(new TicketDuplicateFindResultV1());

		/// <inheritdoc/>
		public Task<TicketDuplicateResolveResultV1> ResolveDuplicatesV1Async(TicketDuplicateResolveRequestV1 request, CancellationToken cancellationToken = default)
			=> Task.FromResult(new TicketDuplicateResolveResultV1([]));
	}

	/// <summary>
	/// A Refit content serializer that delegates to another one and counts how many answers it read.
	/// </summary>
	/// <param name="inner">The serializer that does the work.</param>
	private sealed class CountingContentSerializer(IHttpContentSerializer inner) : IHttpContentSerializer
	{
		private int _reads;

		/// <summary>
		/// Gets the number of answers read so far.
		/// </summary>
		/// <value>The count of reads.</value>
		public int Reads => Volatile.Read(ref _reads);

		/// <inheritdoc/>
		public HttpContent ToHttpContent<T>(T item) => inner.ToHttpContent(item);

		/// <inheritdoc/>
		public async Task<T?> FromHttpContentAsync<T>(HttpContent content, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _reads);
			return await inner.FromHttpContentAsync<T>(content, cancellationToken).ConfigureAwait(false);
		}
	}
}
