// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core;

using GoldBull.ServiceNow.DTFx.Internal;

using LLL.DurableTask.Worker;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Verifies <c>AddITSMServiceNowTicketDedupActivities</c>: what it registers, under which keys and names, and that it can be combined with
/// the Table API activities on the same client.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowTicketDedupRegistrationTests
{
	private static readonly string[] _unkeyedNames = [ServiceNowDTFxConstants.ACT_TICKET_FIND_DUPLICATES_NAME, ServiceNowDTFxConstants.ACT_TICKET_RESOLVE_DUPLICATES_NAME];

	private static int Count(IServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(d => d.ServiceType == serviceType && (key is null ? !d.IsKeyedService : d.IsKeyedService && Equals(d.ServiceKey, key)));

	// The names the worker will register: LLL stores each activity as an object creator that carries its name and version.
	private static List<(string Name, string Version)> ActivityRegistrations(IServiceCollection services)
		=> [.. services
				.Where(static d => d.ServiceType == typeof(ObjectCreator<TaskActivity>) && d.ImplementationInstance is ObjectCreator<TaskActivity>)
				.Select(static d => (ObjectCreator<TaskActivity>)d.ImplementationInstance!)
				.Select(static creator => (creator.Name, creator.Version))];

	private static ServiceCollection CreateServices()
	{
		ServiceCollection services = new();
		services.AddHttpClient();
		return services;
	}

	#region Unkeyed and keyed

	/// <summary>
	/// Verifies that the default registration resolves the ServiceNow implementation as a transient service, and nothing keyed.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupActivities_Default_ResolvesTheServiceNowActivities()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		services.AddDurableTaskWorker(builder => builder.AddITSMServiceNowTicketDedupActivities());
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		ITicketDedupActivities first = provider.GetRequiredService<ITicketDedupActivities>();
		ITicketDedupActivities second = provider.GetRequiredService<ITicketDedupActivities>();

		// Assert
		Assert.IsType<ServiceNowTicketDedupActivities>(first);
		Assert.IsAssignableFrom<TicketDedupActivitiesBase>(first);
		Assert.NotSame(first, second);
		Assert.Equal(ServiceLifetime.Transient, Assert.Single(services, d => d.ServiceType == typeof(ITicketDedupActivities)).Lifetime);
		Assert.Null(provider.GetKeyedService<ITicketDedupActivities>("prod"));
	}

	/// <summary>
	/// Verifies that a service key registers a keyed service only, so several ServiceNow instances can live side by side.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupActivities_WithAServiceKey_RegistersAKeyedServiceOnly()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		services.AddDurableTaskWorker(builder => builder
			.AddITSMServiceNowTicketDedupActivities("prod", tableApiClientServiceKey: "snow-prod")
			.AddITSMServiceNowTicketDedupActivities("test", tableApiClientServiceKey: "snow-test"));
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		ITicketDedupActivities prod = provider.GetRequiredKeyedService<ITicketDedupActivities>("prod");
		ITicketDedupActivities test = provider.GetRequiredKeyedService<ITicketDedupActivities>("test");

		// Assert
		Assert.IsType<ServiceNowTicketDedupActivities>(prod);
		Assert.IsType<ServiceNowTicketDedupActivities>(test);
		Assert.NotSame(prod, test);
		Assert.Null(provider.GetService<ITicketDedupActivities>());
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "snow-prod"));
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "snow-test"));
		Assert.Equal(0, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
	}

	/// <summary>
	/// Verifies that an instance with a service key and no client key gets a client of its own, named after the instance, for each of the three registrations: two instances never
	/// share one client, whose second HTTP client name and settings would be ignored.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowActivities_WithAServiceKeyAndNoClientKey_RegistersTheClientUnderTheServiceKey()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		services.AddDurableTaskWorker(builder => builder
			.AddITSMServiceNowTicketDedupActivities("dedup", httpClientName: "dedup-http")
			.AddITSMServiceNowTableApiActivities("tables", httpClientName: "tables-http")
			.AddITSMServiceNowImportApiActivities("imports", httpClientName: "imports-http"));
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
		Assert.IsType<ServiceNowTicketDedupActivities>(provider.GetRequiredKeyedService<ITicketDedupActivities>("dedup"));
	}

	/// <summary>
	/// Verifies that without a client key the Table API client is registered under the default key "ServiceNow".
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupActivities_WithoutAClientKey_UsesTheDefaultClientKey()
	{
		// Arrange
		ServiceCollection services = CreateServices();

		// Act
		services.AddDurableTaskWorker(builder => builder.AddITSMServiceNowTicketDedupActivities());

		// Assert
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
	}

	/// <summary>
	/// Verifies that a null builder is rejected.
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupActivities_WithANullBuilder_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => ServiceNowDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddITSMServiceNowTicketDedupActivities(null!));
	}

	#endregion

	#region Activity names

	/// <summary>
	/// Verifies that the two activities are registered under the contract's names and versions.
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupActivities_Default_RegistersTheFindAndResolveActivities()
	{
		// Arrange
		ServiceCollection services = CreateServices();

		// Act
		services.AddDurableTaskWorker(builder => builder.AddITSMServiceNowTicketDedupActivities());

		// Assert
		List<(string Name, string Version)> registrations = ActivityRegistrations(services);
		Assert.Equal(2, registrations.Count);
		Assert.Equivalent(_unkeyedNames, registrations.Select(static r => r.Name), strict: false);
		Assert.All(registrations, static r => Assert.Equal(ServiceNowDTFxConstants.ACT_TICKET_FIND_DUPLICATES_VERSION, r.Version));
	}

	/// <summary>
	/// Verifies that a service key is the prefix of both activity names, which is how an orchestration routes a run to one ServiceNow instance.
	/// </summary>
	[Fact]
	public void AddITSMServiceNowTicketDedupActivities_WithAServiceKey_PrefixesTheActivityNamesWithTheKey()
	{
		// Arrange
		ServiceCollection services = CreateServices();

		// Act
		services.AddDurableTaskWorker(builder => builder.AddITSMServiceNowTicketDedupActivities("prod"));

		// Assert
		List<(string Name, string Version)> registrations = ActivityRegistrations(services);
		Assert.Equivalent(_unkeyedNames.Select(static name => $"prod/{name}"), registrations.Select(static r => r.Name), strict: false);
	}

	#endregion

	#region Combined with the Table API activities

	/// <summary>
	/// Verifies that registering the Table API activities and the dedup activities on the same client key leaves one client, one transforming
	/// handler in the pipeline, and both activity sets resolvable.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupActivities_AfterTheTableApiActivities_SharesOneClientAndOneHandler()
	{
		// Arrange
		ServiceCollection services = CreateServices();
		services.AddDurableTaskWorker(builder => builder
			.AddITSMServiceNowTableApiActivities()
			.AddITSMServiceNowTicketDedupActivities());
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		HttpMessageHandler pipeline = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("ServiceNow");
		List<string> handlers = [];
		for (HttpMessageHandler? handler = pipeline; handler is not null; handler = (handler as DelegatingHandler)?.InnerHandler)
		{
			handlers.Add(handler.GetType().Name);
		}

		// Assert
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
		Assert.Equal(1, services.Count(static d => d.IsKeyedService && Equals(d.ServiceKey, "ServiceNow") && d.ServiceType.Name == "ServiceNowTransformingHandler"));
		Assert.Equal(1, handlers.Count(static name => name == "ServiceNowTransformingHandler"));
		Assert.IsType<ServiceNowTicketDedupActivities>(provider.GetRequiredService<ITicketDedupActivities>());
		Assert.NotNull(provider.GetRequiredService<IServiceNowTableApiActivities>());
	}

	/// <summary>
	/// Verifies the other order, and that the dedup activities work through the shared client.
	/// </summary>
	[Fact]
	public async Task AddITSMServiceNowTicketDedupActivities_BeforeTheTableApiActivities_ServesARequestOverTheSharedClient()
	{
		// Arrange
		using StubServiceNowHandler stub = new(_ => ServiceNowRows.Result());
		ServiceCollection services = CreateServices();
		services.AddHttpClient("ServiceNow", client => client.BaseAddress = new Uri("https://example.service-now.com"))
				.ConfigurePrimaryHttpMessageHandler(() => stub);
		services.AddDurableTaskWorker(builder => builder
			.AddITSMServiceNowTicketDedupActivities()
			.AddITSMServiceNowTableApiActivities());
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		ITicketDedupActivities activities = provider.GetRequiredService<ITicketDedupActivities>();

		// Act
		TicketDuplicateFindResultV1 result = await activities.FindDuplicatesV1Async(new TicketDuplicateFindRequestV1("incident", ["Service Desk"], TicketComparisonRules.Parse("""{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}""")));

		// Assert
		Assert.Single(stub.Requests);
		Assert.Single(result.Groups);
		Assert.Equal(1, Count(services, typeof(IServiceNowTableApiClient), "ServiceNow"));
	}

	#endregion
}
