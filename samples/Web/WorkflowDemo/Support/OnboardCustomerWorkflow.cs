// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Support;

/// <summary>The plan a customer signs up for.</summary>
internal enum CustomerPlan
{
	/// <summary>Costs nothing.</summary>
	Free,

	/// <summary>For one person.</summary>
	Pro,

	/// <summary>For a team.</summary>
	Business,
}

/// <summary>A new customer. <see cref="OnboardCustomerWorkflow.INPUT_SCHEMA"/> describes it to the start screen.</summary>
internal sealed record CustomerInput : BaseInput
{
	/// <summary>Gets the customer's name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the customer's address.</summary>
	public required string Email { get; init; }

	/// <summary>Gets the plan.</summary>
	public CustomerPlan Plan { get; init; } = CustomerPlan.Free;

	/// <summary>Gets how many may sign in.</summary>
	public int Seats { get; init; } = 1;

	/// <summary>Gets whether the customer is written to.</summary>
	public bool SendWelcome { get; init; } = true;

	/// <summary>
	/// Gets whether the new account is published to RabbitMQ. The consumer of the demo sets it; without the connection
	/// there is no publish step, and an onboarding that asks for one fails.
	/// </summary>
	public bool Announce { get; init; }
}

/// <summary>An onboarded customer.</summary>
internal sealed record CustomerAccount : BaseResult
{
	/// <summary>Gets the account.</summary>
	public required string AccountId { get; init; }

	/// <summary>Gets whether the welcome went out.</summary>
	public required bool Welcomed { get; init; }
}

/// <summary>
/// Opens an account and welcomes the customer. It shows a sub-workflow that stays visible in the list of instances, and
/// an input schema from which the start screen builds its form. Tags are set by whoever starts it. An onboarding that
/// came in as a RabbitMQ message ends by publishing the account.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class OnboardCustomerWorkflow : WorkflowBase<CustomerInput, CustomerAccount>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "OnboardCustomer";

	/// <summary>
	/// What the start screen builds its form from. Written out, because the schema derived from the type also holds the
	/// open-ended members every workflow input inherits, for which no form can be built.
	/// </summary>
	public const string INPUT_SCHEMA = """
		{
			"type": "object",
			"properties": {
				"name": { "type": "string", "title": "Customer name", "minLength": 1 },
				"email": { "type": "string", "title": "Email", "format": "email", "minLength": 3 },
				"plan": { "title": "Plan", "enum": ["Free", "Pro", "Business"], "default": "Free" },
				"seats": { "type": "integer", "title": "Seats", "minimum": 1, "maximum": 500, "default": 1 },
				"sendWelcome": { "type": "boolean", "title": "Send a welcome", "default": true }
			},
			"required": ["name", "email"]
		}
		""";

	/// <inheritdoc/>
	protected override async Task<CustomerAccount> ExecuteAsync(WorkflowRunContext context, CustomerInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		string accountId = await context.CreateClient<ISupportSteps>().CreateAccountAsync(input.Email).ConfigureAwait(true);

		if (input.SendWelcome)
		{
			await context.CreateSubWorkflow<WelcomeResult>(
				WelcomeCustomerWorkflow.NAME,
				"V1",
				instanceId: null,
				new WelcomeInput { Email = input.Email },
				new SubWorkflowOptions { IsHidden = false }).ConfigureAwait(true);
		}

		CustomerAccount account = new() { AccountId = accountId, Welcomed = input.SendWelcome };
		if (input.Announce)
		{
			// The account is the message id too: a repeated publish of it can be told apart by whoever reads the queue.
			await context.CreateClient<IRabbitMqSteps>()
				.PublishV1Async(new RabbitMqPublishRequestV1(
					DemoRabbitMq.CONNECTION,
					Exchange: "",
					DemoRabbitMq.ANNOUNCEMENT_QUEUE,
					// Null only for a null value.
					JsonPayloadSerializer.Default.Serialize(account)!,
					MessageId: accountId,
					ContentType: "application/json"))
				.ConfigureAwait(true);
		}

		return account;
	}
}

/// <summary>Who to welcome.</summary>
internal sealed record WelcomeInput : BaseInput
{
	/// <summary>Gets the customer's address.</summary>
	public required string Email { get; init; }
}

/// <summary>The welcome that went out.</summary>
internal sealed record WelcomeResult : BaseResult
{
	/// <summary>Gets the address written to.</summary>
	public required string Email { get; init; }
}

/// <summary>The visible sub-workflow of <see cref="OnboardCustomerWorkflow"/>.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class WelcomeCustomerWorkflow : WorkflowBase<WelcomeInput, WelcomeResult>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "WelcomeCustomer";

	/// <inheritdoc/>
	protected override async Task<WelcomeResult> ExecuteAsync(WorkflowRunContext context, WelcomeInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		string written = await context.CreateClient<ISupportSteps>().SendWelcomeAsync(input.Email).ConfigureAwait(true);

		return new WelcomeResult { Email = written };
	}
}
