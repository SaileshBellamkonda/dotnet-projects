// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Kafka;

/// <summary>What the two registrations add: the steps receive nothing, a consumer is one hosted service.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KafkaStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	private const string SUBSCRIPTION = "orders";

	[Theory]
	[InlineData(null, "Kafka/Produce")]
	[InlineData("   ", "Kafka/Produce")]
	[InlineData(SERVICE_KEY, "tenant-a/Kafka/Produce")]
	public void AddKafkaSteps_AddsTheStepUnderItsName(string? serviceKey, string name)
	{
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		_ = builder.AddKafkaSteps(serviceKey);

		Assert.Equal([name], builder.Steps);
	}

	[Fact]
	public void AddKafkaSteps_RegistersNoHostedServiceAndOneTester()
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddKafkaSteps().AddKafkaSteps(SERVICE_KEY);

		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		Assert.NotNull(provider.GetRequiredService<IKafkaSteps>());
		Assert.NotNull(provider.GetRequiredKeyedService<IKafkaSteps>(SERVICE_KEY));
		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "kafka");
		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddKafkaSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = new();
		_ = new RecordingStepWorkerBuilder(services).AddKafkaSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void KafkaStepOptions_ByDefault_AllowNoTopicAndNoPlaintext()
	{
		KafkaStepOptions options = new();

		Assert.Empty(options.AllowedDestinations);
		Assert.False(options.AllowPlaintext);
	}

	// Section 10 of the step library page: a library with allow lists of its own guards its connection type.
	[Theory]
	[InlineData(null, "Kafka/")]
	[InlineData(SERVICE_KEY, "tenant-a/Kafka/")]
	public void AddKafkaSteps_GuardsTheConnectionTypeWithItsStepPrefix(string? serviceKey, string prefix)
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddKafkaSteps(serviceKey);

		Assert.Equal([prefix], Guard(services));
	}

	[Fact]
	public void AddKafkaWorkflowConsumer_GuardsTheConnectionType()
	{
		ServiceCollection services = new();

		_ = services.AddKafkaWorkflowConsumer(SUBSCRIPTION, static options => options.Topic = "orders.in");

		Assert.Equal(["Kafka/"], Guard(services));
	}

	// A group without a committed offset starts at the first record, not at the end as the client would by default.
	[Fact]
	public void AddKafkaWorkflowConsumer_RegistersOneHostedServiceAndItsOptions()
	{
		ServiceCollection services = new();

		_ = services.AddKafkaWorkflowConsumer(SUBSCRIPTION, static options =>
		{
			options.Connection = KafkaStepsHost.NAME;
			options.Topic = "orders.in";
			options.GroupId = "workflow";
			options.Trigger.WorkflowName = "Order";
		});

		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		Assert.Equal("Order", provider.GetRequiredService<IOptionsMonitor<WorkflowTriggerOptions>>().Get(SUBSCRIPTION).WorkflowName);
		KafkaConsumerOptions read = provider.GetRequiredService<IOptionsMonitor<KafkaConsumerOptions>>().Get(SUBSCRIPTION);
		Assert.Equal(("orders.in", "workflow", ""), (read.Topic, read.GroupId, read.DeadLetterTopic));
		Assert.Equal(Confluent.Kafka.AutoOffsetReset.Earliest, read.AutoOffsetReset);
	}

	[Theory]
	[InlineData("", "orders.in", "workflow", "")]
	[InlineData("events", "", "workflow", "")]
	[InlineData("events", "orders.in", "", "")]
	// A dead letter in the source topic would be consumed again
	[InlineData("events", "orders.in", "workflow", "orders.in")]
	public void AddKafkaWorkflowConsumer_UnusableOptions_FailsAtStart(string connection, string topic, string group, string deadLetterTopic)
	{
		ServiceCollection services = new();
		_ = services.AddKafkaWorkflowConsumer(SUBSCRIPTION, options =>
		{
			options.Connection = connection;
			options.Topic = topic;
			options.GroupId = group;
			options.DeadLetterTopic = deadLetterTopic;
			options.Trigger.WorkflowName = "Order";
		});
		using ServiceProvider provider = Build(services);

		_ = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	private static IEnumerable<string> Guard(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetServices<GuardedConnectionType>()
			.Where(static guard => guard.Type == "kafka")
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
