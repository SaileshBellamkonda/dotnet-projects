// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Web.WorkflowDemo.Support;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// Adds the demo's RabbitMQ round trip: a message on <see cref="QUEUE"/> onboards a customer, and the onboarding ends by
/// publishing to <see cref="ANNOUNCEMENT_QUEUE"/>. Nothing here runs without the connection <see cref="CONNECTION"/>.
/// </summary>
/// <remarks>
/// <para>
/// The demo starts no broker and declares no queue. Give it a broker of your own, create the queues
/// <see cref="QUEUE"/>, <see cref="DEAD_LETTER_QUEUE"/> and <see cref="ANNOUNCEMENT_QUEUE"/> there as durable queues,
/// and declare the connection <c>Connections:rabbitmq</c> with <c>Type</c> <c>rabbitmq</c>, <c>Host</c>,
/// <c>Auth:UserName</c> and <c>Auth:Password</c>. It connects with TLS; a broker without it needs
/// <c>Tls</c> <c>false</c> on the connection and <c>Demo:RabbitMq:AllowPlaintext</c> <c>true</c>.
/// </para>
/// <para>
/// A message is a JSON object with <c>name</c> and <c>email</c>, and needs a message id: it names the instance, so the
/// same message onboards once.
/// </para>
/// </remarks>
internal static class DemoRabbitMq
{
	/// <summary>The name of the connection.</summary>
	public const string CONNECTION = "rabbitmq";

	/// <summary>The name of the subscription.</summary>
	public const string SUBSCRIPTION = "customers";

	/// <summary>The queue the demo consumes.</summary>
	public const string QUEUE = "demo.customers";

	/// <summary>The queue of the messages the demo could not handle.</summary>
	public const string DEAD_LETTER_QUEUE = "demo.customers.dead";

	/// <summary>The queue the demo publishes to.</summary>
	public const string ANNOUNCEMENT_QUEUE = "demo.onboarded";

	// Only a message sets announce, so an onboarding somebody starts by hand publishes nothing.
	private const string INPUT = "{name: body.name, email: body.email, announce: `true`}";

	/// <summary>Gets whether the connection is configured.</summary>
	/// <param name="configuration">The configuration of the demo.</param>
	/// <returns><see langword="true"/> when the section <c>Connections:rabbitmq</c> is there.</returns>
	public static bool IsConfigured(IConfiguration configuration) => configuration.GetSection($"Connections:{CONNECTION}").Exists();

	/// <summary>Registers the connections and the consumer. The publish step belongs to the worker of the support hub.</summary>
	/// <param name="builder">The builder of the API app.</param>
	public static void AddDemoRabbitMq(this WebApplicationBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.Services.AddConnections(builder.Configuration);
		bool allowPlaintext = builder.Configuration.GetValue("Demo:RabbitMq:AllowPlaintext", defaultValue: false);
		builder.Services.Configure<RabbitMqStepOptions>(options =>
		{
			options.AllowPlaintext = allowPlaintext;
			// The default exchange, which delivers to the queue the routing key names.
			options.AllowedDestinations.Add($"/{ANNOUNCEMENT_QUEUE}");
		});
		builder.Services.AddRabbitMqWorkflowConsumer(SUBSCRIPTION, static options =>
		{
			options.Connection = CONNECTION;
			options.Queue = QUEUE;
			options.DeadLetterQueue = DEAD_LETTER_QUEUE;
			options.Trigger.WorkflowName = OnboardCustomerWorkflow.NAME;
			options.Trigger.WorkflowVersion = "V1";
			options.Trigger.Input = INPUT;
			options.Trigger.ClientServiceKey = DemoHubs.SUPPORT;
		});
	}
}
