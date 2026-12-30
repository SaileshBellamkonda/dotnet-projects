// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.Web.WorkflowDemo.Support;
using GoldBull.Workflow.Triggers;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The demo with and without a RabbitMQ connection, on the in-memory store. No broker runs: the connection these tests
/// give names a port that nothing answers on, and a message is handed to what the consumer hands its messages to.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoRabbitMqTests
{
	private static readonly string[] s_connection =
	[
		"--Connections:rabbitmq:Type=rabbitmq",
		"--Connections:rabbitmq:Host=127.0.0.1",
		"--Connections:rabbitmq:Port=1",
		"--Connections:rabbitmq:Tls=false",
		"--Connections:rabbitmq:Auth:UserName=demo",
		"--Connections:rabbitmq:Auth:Password=demo",
		"--Demo:RabbitMq:AllowPlaintext=true",
	];

	[Fact]
	public async Task WithoutAConnection_NothingConsumesAndThereIsNoPublishStep()
	{
		RunningDemo demo = await StartAsync();
		await using (demo.ConfigureAwait(true))
		{
			Assert.DoesNotContain(demo.Api.Services.GetServices<IHostedService>(), IsRabbitMq);
			Assert.Null(demo.Api.Services.GetService<IRabbitMqSteps>());
		}
	}

	[Fact]
	public async Task WithAConnection_AMessageOnboardsACustomerWhoIsThenAnnounced()
	{
		RunningDemo demo = await StartAsync(s_connection);
		await using (demo.ConfigureAwait(true))
		{
			Assert.Single(demo.Api.Services.GetServices<IHostedService>(), IsRabbitMq);

			WorkflowTriggerResult result = await demo.Api.Services.GetRequiredService<IWorkflowTriggerProcessor>().ProcessAsync(
				DemoRabbitMq.SUBSCRIPTION,
				new WorkflowTriggerMessage(
					"signup-1",
					Subject: null,
					"application/json",
					"""{"name":"Ada","email":"ada@example.com"}"""u8.ToArray(),
					new Dictionary<string, string>(),
					SentAt: null),
				TestContext.Current.CancellationToken);
			Assert.Equal(WorkflowTriggerOutcome.Accepted, result.Outcome);

			// The account is opened and the welcome goes out; the publish then fails, because no broker answers.
			using DemoHubDriver support = new(demo, DemoHubs.SUPPORT);
			string instanceId = $"msg:{DemoRabbitMq.SUBSCRIPTION}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("signup-1")))}";
			WorkflowSnapshot state = await support.UntilStatusAsync(instanceId, WorkflowStatus.Failed);
			Assert.Contains(DemoRabbitMq.CONNECTION, state.FailureDetails?.ErrorMessage, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Fact]
	public async Task WithAConnection_AnOnboardingStartedByHandPublishesNothing()
	{
		RunningDemo demo = await StartAsync(s_connection);
		await using (demo.ConfigureAwait(true))
		{
			using DemoHubDriver support = new(demo, DemoHubs.SUPPORT);
			string instanceId = DemoHubDriver.NewId();
			await support.Client.StartWorkflowAsync(
				instanceId,
				OnboardCustomerWorkflow.NAME,
				"V1",
				new CustomerInput { Name = "Ada", Email = "ada@example.com" },
				cancellationToken: TestContext.Current.CancellationToken);

			Assert.True((await support.ResultAsync<CustomerAccount>(instanceId)).Welcomed);
		}
	}

	private static bool IsRabbitMq(IHostedService service) => service.GetType().Namespace?.Contains("RabbitMq", StringComparison.Ordinal) == true;

	private static Task<RunningDemo> StartAsync(params string[] more) => Program.StartAsync(
		DemoFixture.Arguments([$"--{DemoOptions.STORE_KEY}=InMemory", .. more]),
		cancellationToken: TestContext.Current.CancellationToken);
}
