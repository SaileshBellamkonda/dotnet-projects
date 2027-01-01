// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;
using GoldBull.Workflow.Attributes;

namespace GoldBull.OpsRotaPlus.Workflow.CustomSteps;

/// <summary>What to tell somebody of an assignment group.</summary>
/// <param name="AssignmentGroupId">The group.</param>
/// <param name="Subject">A line that names the matter.</param>
/// <param name="Message">The matter. E-mail addresses and phone numbers are masked before a step sends it.</param>
/// <param name="Urgent">Whether somebody has to answer now.</param>
internal sealed record ReachRequest(Guid AssignmentGroupId, string Subject, string Message, bool Urgent) : BaseInput;

/// <summary>Who was told, and how.</summary>
/// <param name="ReachedUserId">The person, or <see langword="null"/> when nobody was reached.</param>
/// <param name="Channel"><c>email</c>, <c>phone</c> or <c>none</c>.</param>
/// <param name="Tried">The people tried, in order.</param>
internal sealed record ReachResult(Guid? ReachedUserId, string Channel, IReadOnlyList<Guid> Tried) : BaseResult;

/// <summary>
/// Finds who is available and tells them: by e-mail when it can wait, and by SMS and a call when it cannot, going on to
/// the next person while a call is not answered.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = NAME, Version = "V1", Label = "Reach somebody", Description = "Tells somebody of an assignment group, and calls until one answers when it is urgent.", ConnectionsMarked = true)]
internal sealed class ReachSomebodyWorkflow : WorkflowBase<ReachRequest, ReachResult>
{
	/// <summary>The name of the workflow.</summary>
	public const string NAME = "Sample/ReachSomebody";

	/// <summary>The most people tried.</summary>
	private const int MOST_PEOPLE = 5;

	/// <summary>The most times a call that is still going on is asked about.</summary>
	private const int MOST_CHECKS = 12;

	/// <inheritdoc/>
	protected override async Task<ReachResult> ExecuteAsync(WorkflowRunContext context, ReachRequest input)
	{
		// The steps of OpsRotaPlus. They look up addresses and numbers from the id of a person when they send.
		IOpsRotaPlusCoreSteps rota = context.CreateClient<IOpsRotaPlusCoreSteps>();
		IOpsRotaPlusEmailNotificationSteps email = context.CreateClient<IOpsRotaPlusEmailNotificationSteps>();
		IOpsRotaPlusSmsNotificationSteps sms = context.CreateClient<IOpsRotaPlusSmsNotificationSteps>();
		IOpsRotaPlusPhoneCallNotificationSteps phone = context.CreateClient<IOpsRotaPlusPhoneCallNotificationSteps>();

		MaskedText subject = new(input.Subject);
		MaskedText message = new(input.Message);
		List<Guid> tried = [];

		while (tried.Count < MOST_PEOPLE)
		{
			// The time of the run, not of the clock: a workflow is run again from its history.
			DateTimeOffset now = context.CurrentUtcDateTime;
			Guid? available = await rota.GetNextAvailableResourceAsync(input.AssignmentGroupId, now, now.AddHours(1), [.. tried]).ConfigureAwait(true);
			if (available is not { } person)
			{
				break;
			}

			tried.Add(person);

			if (!input.Urgent)
			{
				if (await email.SendEmailAsync(person, subject, message).ConfigureAwait(true))
				{
					return new ReachResult(person, "email", tried);
				}

				continue;
			}

			await sms.SendSmsAsync(person, subject).ConfigureAwait(true);
			if (await phone.MakePhoneCallAsync(person, message).ConfigureAwait(true) is not { } call)
			{
				continue;
			}

			PhoneCallStatus status = await phone.GetPhoneCallStatusAsync(call).ConfigureAwait(true);
			for (int check = 0; check < MOST_CHECKS && status is PhoneCallStatus.Queued or PhoneCallStatus.Ringing or PhoneCallStatus.InProgress; check++)
			{
				await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(5), state: true).ConfigureAwait(true);
				status = await phone.GetPhoneCallStatusAsync(call).ConfigureAwait(true);
			}

			if (status == PhoneCallStatus.Completed)
			{
				return new ReachResult(person, "phone", tried);
			}
		}

		return new ReachResult(ReachedUserId: null, "none", tried);
	}
}
