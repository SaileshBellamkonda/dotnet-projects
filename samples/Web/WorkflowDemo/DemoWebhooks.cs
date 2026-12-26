// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Web.WorkflowDemo.Support;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The one webhook of the demo: a signed delivery opens a support ticket. <c>Send-DemoWebhook.ps1</c> sends one.
/// </summary>
internal static class DemoWebhooks
{
	/// <summary>The name of the hook, so <c>POST v1/api/support/webhooks/tickets</c>.</summary>
	public const string TICKETS_HOOK = "tickets";

	/// <summary>The configuration key of the development secret.</summary>
	public const string SECRET_KEY = "Demo:Webhook:Secret";

	/// <summary>Gets the hooks of the demo.</summary>
	/// <returns>The hooks, keyed by name.</returns>
	/// <remarks>Signed as GitHub signs, so the sender needs nothing but the secret. The ticket id is the delivery's <c>id</c>.</remarks>
	public static Dictionary<string, WorkflowWebhookOptions> Create() => new(StringComparer.OrdinalIgnoreCase)
	{
		[TICKETS_HOOK] = new()
		{
			TaskHub = DemoHubs.SUPPORT,
			Scheme = "GitHub",
			Secret = $"secret:config:{SECRET_KEY}",
			WorkflowName = TicketEscalationWorkflow.NAME,
			WorkflowVersion = "V1",
			Input = "{ticketId: body.id, subject: body.subject}",
		},
	};
}
