// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Support;

/// <summary>A support ticket.</summary>
internal sealed record TicketInput : BaseInput
{
	/// <summary>Gets the ticket.</summary>
	public required string TicketId { get; init; }

	/// <summary>Gets what the customer wrote about.</summary>
	public string Subject { get; init; } = "Where is my parcel?";

	/// <summary>Gets how long the agent on duty has to take the ticket before it is escalated.</summary>
	public int AcknowledgeWithinSeconds { get; init; } = 120;

	/// <summary>Gets how long after the acknowledgement the ticket is closed.</summary>
	public int FollowUpAfterSeconds { get; init; } = 30;
}

/// <summary>How a ticket ended.</summary>
internal sealed record TicketResult : BaseResult
{
	/// <summary>Gets whether the team lead had to be called in.</summary>
	public required bool Escalated { get; init; }

	/// <summary>Gets who took the ticket.</summary>
	public string? AcknowledgedBy { get; init; }
}

/// <summary>The data of the event <c>Acknowledged</c>, for example <c>{"by":"sam"}</c>.</summary>
/// <param name="By">Who takes the ticket.</param>
internal sealed record Acknowledgement(string? By);

/// <summary>Where a ticket stands: the workflow's custom status.</summary>
/// <param name="Stage">What it waits for or does.</param>
/// <param name="Escalated">Whether the team lead was called in.</param>
internal sealed record TicketStage(string Stage, bool Escalated);

/// <summary>
/// A ticket that must be taken in time. It shows an event with a timeout, a durable timer and a custom status, and it
/// is a good one to suspend, resume and terminate: an event raised while it is suspended waits for the resume.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class TicketEscalationWorkflow : WorkflowBase<TicketInput, TicketResult>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "TicketEscalation";

	/// <summary>The event that says somebody takes the ticket.</summary>
	public const string ACKNOWLEDGED_EVENT = "Acknowledged";

	private string _stage = "assigning";

	private bool _escalated;

	/// <inheritdoc/>
	protected override async Task<TicketResult> ExecuteAsync(WorkflowRunContext context, TicketInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		ISupportSteps support = context.CreateClient<ISupportSteps>();
		await support.AssignTicketAsync(input.TicketId).ConfigureAwait(true);

		_stage = $"waiting for the event {ACKNOWLEDGED_EVENT}";
		Acknowledgement? acknowledgement;
		try
		{
			acknowledgement = await context.ReceiveEvent<Acknowledgement?>(ACKNOWLEDGED_EVENT, TimeSpan.FromSeconds(input.AcknowledgeWithinSeconds)).ConfigureAwait(true);
		}
		catch (EventReceiveTimeoutException)
		{
			_escalated = true;
			await support.EscalateTicketAsync(input.TicketId).ConfigureAwait(true);
			acknowledgement = await context.ReceiveEvent<Acknowledgement?>(ACKNOWLEDGED_EVENT).ConfigureAwait(true);
		}

		_stage = "following up";
		await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(input.FollowUpAfterSeconds), true).ConfigureAwait(true);
		await support.CloseTicketAsync(input.TicketId).ConfigureAwait(true);
		_stage = "closed";

		return new TicketResult { Escalated = _escalated, AcknowledgedBy = acknowledgement?.By };
	}

	/// <inheritdoc/>
	protected override object? OnGetStatus() => new TicketStage(_stage, _escalated);
}
