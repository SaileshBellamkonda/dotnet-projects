// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>What the two registrations add: the steps receive nothing, a consumer is one hosted service.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	private const string SUBSCRIPTION = "orders";

	[Theory]
	[InlineData(null, "Sqs/Send")]
	[InlineData("   ", "Sqs/Send")]
	[InlineData(SERVICE_KEY, "tenant-a/Sqs/Send")]
	public void AddSqsSteps_AddsTheStepUnderItsName(string? serviceKey, string name)
	{
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		_ = builder.AddSqsSteps(serviceKey);

		Assert.Equal([name], builder.Steps);
	}

	[Fact]
	public void AddSqsSteps_RegistersNoHostedServiceAndOneTester()
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddSqsSteps().AddSqsSteps(SERVICE_KEY);

		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		Assert.NotNull(provider.GetRequiredService<ISqsSteps>());
		Assert.NotNull(provider.GetRequiredKeyedService<ISqsSteps>(SERVICE_KEY));
		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "sqs");
		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddSqsSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = new();
		_ = new RecordingStepWorkerBuilder(services).AddSqsSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void SqsStepOptions_ByDefault_AllowNoQueueAndNoPlaintext()
	{
		SqsStepOptions options = new();

		Assert.Empty(options.AllowedDestinations);
		Assert.False(options.AllowPlaintext);
	}

	// Section 10 of the step library page: a library with allow lists of its own guards its connection type.
	[Theory]
	[InlineData(null, "Sqs/")]
	[InlineData(SERVICE_KEY, "tenant-a/Sqs/")]
	public void AddSqsSteps_GuardsTheConnectionTypeWithItsStepPrefix(string? serviceKey, string prefix)
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddSqsSteps(serviceKey);

		Assert.Equal([prefix], Guard(services));
	}

	[Fact]
	public void AddSqsWorkflowConsumer_GuardsTheConnectionType()
	{
		ServiceCollection services = new();

		_ = services.AddSqsWorkflowConsumer(SUBSCRIPTION, static options => options.Queue = "orders-in");

		Assert.Equal(["Sqs/"], Guard(services));
	}

	[Fact]
	public void AddSqsWorkflowConsumer_RegistersOneHostedServiceAndItsOptions()
	{
		ServiceCollection services = new();

		_ = services.AddSqsWorkflowConsumer(SUBSCRIPTION, static options =>
		{
			options.Connection = SqsStepsHost.NAME;
			options.Queue = "orders-in";
			options.DeadLetterQueue = "orders-dead";
			options.Trigger.WorkflowName = "Order";
		});

		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		Assert.Equal("Order", provider.GetRequiredService<IOptionsMonitor<WorkflowTriggerOptions>>().Get(SUBSCRIPTION).WorkflowName);
		SqsConsumerOptions read = provider.GetRequiredService<IOptionsMonitor<SqsConsumerOptions>>().Get(SUBSCRIPTION);
		Assert.Equal(("orders-in", "orders-dead"), (read.Queue, read.DeadLetterQueue));
	}

	[Theory]
	[InlineData("", "orders-in", "orders-dead")]
	[InlineData("events", "", "orders-dead")]
	// A consumer has to name where a rejected message goes
	[InlineData("events", "orders-in", "")]
	// A dead letter in the source queue would be consumed again
	[InlineData("events", "orders-in", "orders-in")]
	public void AddSqsWorkflowConsumer_UnusableOptions_FailsAtStart(string connection, string queue, string deadLetterQueue)
	{
		ServiceCollection services = new();
		_ = services.AddSqsWorkflowConsumer(SUBSCRIPTION, options =>
		{
			options.Connection = connection;
			options.Queue = queue;
			options.DeadLetterQueue = deadLetterQueue;
			options.Trigger.WorkflowName = "Order";
		});
		using ServiceProvider provider = Build(services);

		_ = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	// The rule of a send: a queue is named, never addressed
	[Theory]
	[InlineData("https://sqs.example.test/000000000000/orders", "orders-dead", 60)]
	[InlineData("orders/../payments", "orders-dead", 60)]
	[InlineData("orders-in", "orders/dead", 60)]
	[InlineData("orders.fifo", "orders-dead", 60)]
	[InlineData("orders-in", "orders-dead.fifo", 60)]
	[InlineData("orders-in", "orders-dead", 1)]
	[InlineData("orders-in", "orders-dead", 43201)]
	public void AddSqsWorkflowConsumer_AddressOrUnusableVisibility_FailsAtStart(string queue, string deadLetterQueue, int visibilitySeconds)
	{
		ServiceCollection services = new();
		_ = services.AddSqsWorkflowConsumer(SUBSCRIPTION, options =>
		{
			options.Connection = SqsStepsHost.NAME;
			options.Queue = queue;
			options.DeadLetterQueue = deadLetterQueue;
			options.VisibilityTimeout = TimeSpan.FromSeconds(visibilitySeconds);
			options.Trigger.WorkflowName = "Order";
		});
		using ServiceProvider provider = Build(services);

		_ = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	private static IEnumerable<string> Guard(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetServices<GuardedConnectionType>()
			.Where(static guard => guard.Type == "sqs")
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
