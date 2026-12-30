// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.ServiceBus;

/// <summary>What the two registrations add: the steps receive nothing, a consumer is one hosted service.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceBusStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	private const string SUBSCRIPTION = "orders";

	[Theory]
	[InlineData(null, "ServiceBus/Send")]
	[InlineData("   ", "ServiceBus/Send")]
	[InlineData(SERVICE_KEY, "tenant-a/ServiceBus/Send")]
	public void AddServiceBusSteps_AddsTheStepUnderItsName(string? serviceKey, string name)
	{
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		_ = builder.AddServiceBusSteps(serviceKey);

		Assert.Equal([name], builder.Steps);
	}

	[Fact]
	public void AddServiceBusSteps_RegistersNoHostedServiceAndOneTester()
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddServiceBusSteps().AddServiceBusSteps(SERVICE_KEY);

		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		Assert.NotNull(provider.GetRequiredService<IServiceBusSteps>());
		Assert.NotNull(provider.GetRequiredKeyedService<IServiceBusSteps>(SERVICE_KEY));
		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "servicebus");
		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddServiceBusSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = new();
		_ = new RecordingStepWorkerBuilder(services).AddServiceBusSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void ServiceBusStepOptions_ByDefault_AllowNoDestinationAndNoPlaintext()
	{
		ServiceBusStepOptions options = new();

		Assert.Empty(options.AllowedDestinations);
		Assert.False(options.AllowPlaintext);
	}

	// Section 10 of the step library page: a library with allow lists of its own guards its connection type.
	[Theory]
	[InlineData(null, "ServiceBus/")]
	[InlineData(SERVICE_KEY, "tenant-a/ServiceBus/")]
	public void AddServiceBusSteps_GuardsTheConnectionTypeWithItsStepPrefix(string? serviceKey, string prefix)
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddServiceBusSteps(serviceKey);

		Assert.Equal([prefix], Guard(services));
	}

	[Fact]
	public void AddServiceBusWorkflowConsumer_GuardsTheConnectionType()
	{
		ServiceCollection services = new();

		_ = services.AddServiceBusWorkflowConsumer(SUBSCRIPTION, static options => options.Queue = "orders.in");

		Assert.Equal(["ServiceBus/"], Guard(services));
	}

	[Theory]
	[InlineData("orders.in", "", "")]
	[InlineData("", "events", "orders")]
	public void AddServiceBusWorkflowConsumer_RegistersOneHostedServiceAndItsTriggerOptions(string queue, string topic, string subscription)
	{
		ServiceCollection services = new();

		_ = services.AddServiceBusWorkflowConsumer(SUBSCRIPTION, options =>
		{
			options.Connection = ServiceBusStepsHost.NAME;
			options.Queue = queue;
			options.Topic = topic;
			options.Subscription = subscription;
			options.Trigger.WorkflowName = "Order";
		});

		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		Assert.Equal("Order", provider.GetRequiredService<IOptionsMonitor<WorkflowTriggerOptions>>().Get(SUBSCRIPTION).WorkflowName);
		ServiceBusConsumerOptions read = provider.GetRequiredService<IOptionsMonitor<ServiceBusConsumerOptions>>().Get(SUBSCRIPTION);
		Assert.Equal((queue, topic, subscription), (read.Queue, read.Topic, read.Subscription));
	}

	[Theory]
	[InlineData("", "orders.in", "", "", 60)]
	[InlineData("bus", "", "", "", 60)]
	// A topic is read through a subscription, and a consumer has one source.
	[InlineData("bus", "", "events", "", 60)]
	[InlineData("bus", "", "", "orders", 60)]
	[InlineData("bus", "orders.in", "events", "orders", 60)]
	[InlineData("bus", "orders.in", "", "orders", 60)]
	[InlineData("bus", "orders.in", "", "", 0)]
	public void AddServiceBusWorkflowConsumer_UnusableOptions_FailsAtStart(string connection, string queue, string topic, string subscription, int renewalSeconds)
	{
		ServiceCollection services = new();
		_ = services.AddServiceBusWorkflowConsumer(SUBSCRIPTION, options =>
		{
			options.Connection = connection;
			options.Queue = queue;
			options.Topic = topic;
			options.Subscription = subscription;
			options.MaxLockRenewalDuration = TimeSpan.FromSeconds(renewalSeconds);
			options.Trigger.WorkflowName = "Order";
		});
		using ServiceProvider provider = Build(services);

		_ = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	private static IEnumerable<string> Guard(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetServices<GuardedConnectionType>()
			.Where(static guard => guard.Type == "servicebus")
			.SelectMany(static guard => guard.OwnerStepPrefixes)
			.Distinct(StringComparer.Ordinal)];
	}

	private static ServiceProvider Build(ServiceCollection services)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		_ = services.AddSingleton<IConfiguration>(configuration).AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
