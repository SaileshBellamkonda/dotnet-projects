// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>What the two registrations add: the steps receive nothing, a consumer is one hosted service.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RabbitMqStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	private const string SUBSCRIPTION = "orders";

	[Theory]
	[InlineData(null, "RabbitMq/Publish")]
	[InlineData("   ", "RabbitMq/Publish")]
	[InlineData(SERVICE_KEY, "tenant-a/RabbitMq/Publish")]
	public void AddRabbitMqSteps_AddsTheStepUnderItsName(string? serviceKey, string name)
	{
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		_ = builder.AddRabbitMqSteps(serviceKey);

		Assert.Equal([name], builder.Steps);
	}

	[Fact]
	public void AddRabbitMqSteps_RegistersNoHostedServiceAndOneTester()
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddRabbitMqSteps().AddRabbitMqSteps(SERVICE_KEY);

		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		Assert.NotNull(provider.GetRequiredService<IRabbitMqSteps>());
		Assert.NotNull(provider.GetRequiredKeyedService<IRabbitMqSteps>(SERVICE_KEY));
		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "rabbitmq");
		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddRabbitMqSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = new();
		_ = new RecordingStepWorkerBuilder(services).AddRabbitMqSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void RabbitMqStepOptions_ByDefault_AllowNoDestinationAndNoPlaintext()
	{
		RabbitMqStepOptions options = new();

		Assert.Empty(options.AllowedDestinations);
		Assert.False(options.AllowPlaintext);
	}

	// Section 10 of the step library page: a library with allow lists of its own guards its connection type.
	[Theory]
	[InlineData(null, "RabbitMq/")]
	[InlineData(SERVICE_KEY, "tenant-a/RabbitMq/")]
	public void AddRabbitMqSteps_GuardsTheConnectionTypeWithItsStepPrefix(string? serviceKey, string prefix)
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddRabbitMqSteps(serviceKey);

		Assert.Equal([prefix], Guard(services));
	}

	[Fact]
	public void AddRabbitMqWorkflowConsumer_GuardsTheConnectionType()
	{
		ServiceCollection services = new();

		_ = services.AddRabbitMqWorkflowConsumer(SUBSCRIPTION, static options => options.Queue = "orders.in");

		Assert.Equal(["RabbitMq/"], Guard(services));
	}

	private static IEnumerable<string> Guard(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetServices<GuardedConnectionType>()
			.Where(static guard => guard.Type == "rabbitmq")
			.SelectMany(static guard => guard.OwnerStepPrefixes)
			.Distinct(StringComparer.Ordinal)];
	}

	[Fact]
	public void AddRabbitMqWorkflowConsumer_RegistersOneHostedServiceAndItsTriggerOptions()
	{
		ServiceCollection services = new();

		_ = services.AddRabbitMqWorkflowConsumer(SUBSCRIPTION, static options =>
		{
			options.Connection = RabbitMqStepsHost.NAME;
			options.Queue = "orders.in";
			options.DeadLetterQueue = "orders.dead";
			options.Trigger.WorkflowName = "Order";
			options.Trigger.HeaderAllowList.Add("x-tenant");
		});

		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		WorkflowTriggerOptions trigger = provider.GetRequiredService<IOptionsMonitor<WorkflowTriggerOptions>>().Get(SUBSCRIPTION);
		Assert.Equal("Order", trigger.WorkflowName);
		Assert.Equal(["x-tenant"], trigger.HeaderAllowList);
		Assert.Equal("orders.in", provider.GetRequiredService<IOptionsMonitor<RabbitMqConsumerOptions>>().Get(SUBSCRIPTION).Queue);
	}

	[Theory]
	[InlineData("", "orders.in", "orders.dead", false)]
	[InlineData("broker", "", "orders.dead", false)]
	// Exactly one way to dead letter, and never back into the queue that is consumed.
	[InlineData("broker", "orders.in", null, false)]
	[InlineData("broker", "orders.in", "orders.dead", true)]
	[InlineData("broker", "orders.in", "orders.in", false)]
	public void AddRabbitMqWorkflowConsumer_UnusableOptions_FailsAtStart(string connection, string queue, string? deadLetterQueue, bool brokerDeadLettering)
	{
		ServiceCollection services = new();
		_ = services.AddRabbitMqWorkflowConsumer(SUBSCRIPTION, options =>
		{
			options.Connection = connection;
			options.Queue = queue;
			options.DeadLetterQueue = deadLetterQueue;
			options.UseBrokerDeadLettering = brokerDeadLettering;
			options.Trigger.WorkflowName = "Order";
		});
		using ServiceProvider provider = Build(services);

		_ = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	private static ServiceProvider Build(ServiceCollection services)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		_ = services.AddSingleton<IConfiguration>(configuration).AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
