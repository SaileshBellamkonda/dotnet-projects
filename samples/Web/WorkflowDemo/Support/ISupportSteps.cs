// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Support;

/// <summary>The help desk and the customer accounts.</summary>
internal interface ISupportSteps
{
	/// <summary>Gives a ticket to whoever is on duty.</summary>
	/// <param name="ticketId">The ticket.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns who got it.</returns>
	[Step(Name = "Support.AssignTicket", Version = "V1")]
	Task<string> AssignTicketAsync(string ticketId, CancellationToken cancellationToken = default);

	/// <summary>Takes a ticket nobody answered to the team lead.</summary>
	/// <param name="ticketId">The ticket.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns who got it.</returns>
	[Step(Name = "Support.EscalateTicket", Version = "V1")]
	Task<string> EscalateTicketAsync(string ticketId, CancellationToken cancellationToken = default);

	/// <summary>Closes a ticket.</summary>
	/// <param name="ticketId">The ticket.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the ticket.</returns>
	[Step(Name = "Support.CloseTicket", Version = "V1")]
	Task<string> CloseTicketAsync(string ticketId, CancellationToken cancellationToken = default);

	/// <summary>Opens an account for a new customer.</summary>
	/// <param name="email">The customer's address.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the account's id.</returns>
	[Step(Name = "Support.CreateAccount", Version = "V1")]
	Task<string> CreateAccountAsync(string email, CancellationToken cancellationToken = default);

	/// <summary>Writes to a new customer.</summary>
	/// <param name="email">The customer's address.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the address written to.</returns>
	[Step(Name = "Support.SendWelcome", Version = "V1")]
	Task<string> SendWelcomeAsync(string email, CancellationToken cancellationToken = default);
}

/// <summary>A help desk that only writes down what it was asked.</summary>
/// <param name="logger">Where it writes.</param>
internal sealed class SupportSteps(ILogger<SupportSteps> logger) : ISupportSteps
{
	/// <inheritdoc/>
	public Task<string> AssignTicketAsync(string ticketId, CancellationToken cancellationToken = default)
	{
		DemoLog.FakeCall(logger, "ticket assigned", ticketId);
		return Task.FromResult("agent-on-duty");
	}

	/// <inheritdoc/>
	public Task<string> EscalateTicketAsync(string ticketId, CancellationToken cancellationToken = default)
	{
		DemoLog.FakeCall(logger, "ticket escalated", ticketId);
		return Task.FromResult("team-lead");
	}

	/// <inheritdoc/>
	public Task<string> CloseTicketAsync(string ticketId, CancellationToken cancellationToken = default)
	{
		DemoLog.FakeCall(logger, "ticket closed", ticketId);
		return Task.FromResult(ticketId);
	}

	/// <inheritdoc/>
	public Task<string> CreateAccountAsync(string email, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(email);

		DemoLog.FakeCall(logger, "account opened", "a new customer");
		return Task.FromResult($"account-{email.Split('@')[0]}");
	}

	/// <inheritdoc/>
	public Task<string> SendWelcomeAsync(string email, CancellationToken cancellationToken = default)
	{
		DemoLog.FakeCall(logger, "welcome sent", "a new customer");
		return Task.FromResult(email);
	}
}
