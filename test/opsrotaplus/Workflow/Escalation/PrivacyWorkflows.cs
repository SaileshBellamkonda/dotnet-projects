// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow;
using GoldBull.Workflow.Attributes;
using GoldBull.Workflow.Engine;

namespace GoldBull.OpsRotaPlus.Workflow.Escalation;

/// <summary>
/// Runs every public send and status step through its typed client, with host-written text as a caller writes it. The text
/// is a constant of the code and not the workflow input, which would itself be recorded.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class SendEverythingWorkflow : WorkflowBase<RepairInput, SendEverythingResult>
{
	public const string NAME = "Test/SendEverything";
	public const int SENDS = 16;

	protected override async Task<SendEverythingResult> ExecuteAsync(WorkflowRunContext context, RepairInput input)
	{
		Guid user = PrivacyHost.UserId;
		Guid group = PrivacyHost.GroupId;
		const string text = PrivacySeeds.TEXT;
		IOpsRotaPlusEmailNotificationSteps email = context.CreateClient<IOpsRotaPlusEmailNotificationSteps>();
		IOpsRotaPlusSmsNotificationSteps sms = context.CreateClient<IOpsRotaPlusSmsNotificationSteps>();
		IOpsRotaPlusSmsStatusSteps smsStatus = context.CreateClient<IOpsRotaPlusSmsStatusSteps>();
		IOpsRotaPlusPhoneCallNotificationSteps phone = context.CreateClient<IOpsRotaPlusPhoneCallNotificationSteps>();
		IOpsRotaPlusPushNotificationSteps push = context.CreateClient<IOpsRotaPlusPushNotificationSteps>();
		IOpsRotaPlusSlackNotificationSteps slack = context.CreateClient<IOpsRotaPlusSlackNotificationSteps>();
		IOpsRotaPlusTeamsNotificationSteps teams = context.CreateClient<IOpsRotaPlusTeamsNotificationSteps>();
		IOpsRotaPlusWebhookNotificationSteps webhook = context.CreateClient<IOpsRotaPlusWebhookNotificationSteps>();
		List<string> answers = [];

		await CallAsync(() => email.SendEmailAsync(user, text, text)).ConfigureAwait(true);
		await CallAsync(() => sms.SendSmsAsync(user, text)).ConfigureAwait(true);
		await CallAsync(() => smsStatus.GetSmsStatusAsync("sms-1")).ConfigureAwait(true);
		await CallAsync(() => phone.MakePhoneCallAsync(user, text)).ConfigureAwait(true);
		await CallAsync(() => phone.GetPhoneCallStatusAsync("call-1")).ConfigureAwait(true);
		await CallAsync(() => push.SendPushNotificationAsync(user, text)).ConfigureAwait(true);
		await CallAsync(() => slack.SendSlackMessageToUserAsync(user, text)).ConfigureAwait(true);
		await CallAsync(() => slack.SendSlackMessageToGroupAsync(group, text)).ConfigureAwait(true);
		await CallAsync(() => slack.SendSlackMessageToTargetAsync("ops", text)).ConfigureAwait(true);
		await CallAsync(() => teams.SendTeamsMessageToUserAsync(user, text)).ConfigureAwait(true);
		await CallAsync(() => teams.SendTeamsMessageToGroupAsync(group, text)).ConfigureAwait(true);
		await CallAsync(() => teams.SendTeamsMessageToTargetAsync("ops", text)).ConfigureAwait(true);
		await CallAsync(() => webhook.SendWebhookToUserAsync(user, text)).ConfigureAwait(true);
		await CallAsync(() => webhook.SendWebhookToGroupAsync(group, text)).ConfigureAwait(true);
		await CallAsync(() => webhook.SendWebhookToConnectionAsync(PrivacyHost.CONNECTION, text)).ConfigureAwait(true);

		// The same steps with a subject that differs from the body, as an e-mail has.
		await CallAsync(() => email.SendEmailAsync(user, "On call: " + text, text)).ConfigureAwait(true);

		return new SendEverythingResult { Answers = answers };

		async Task CallAsync<TResult>(Func<Task<TResult>> call)
		{
			try
			{
				answers.Add($"{await call().ConfigureAwait(true)}");
			}
			catch (StepFailedException failure)
			{
				answers.Add(failure.Message);
			}
		}
	}
}

/// <summary>Calls a send step by its name with a plain string, which nothing masks before it is recorded.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class SendByNameWorkflow : WorkflowBase<RepairInput, RepairResult>
{
	public const string NAME = "Test/SendByName";

	protected override async Task<RepairResult> ExecuteAsync(WorkflowRunContext context, RepairInput input)
	{
		_ = await context.ScheduleStep<bool>("OpsRotaPlus/SendEmail", "V1", PrivacyHost.UserId, PrivacySeeds.TEXT, "body").ConfigureAwait(true);
		return new RepairResult();
	}
}

/// <summary>An automation workflow that returns a contact detail.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow engine creates it.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class LeakyRepairWorkflow : WorkflowBase<RepairInput, LeakyRepairResult>
{
	public const string NAME = "Test/LeakyRepair";

	protected override Task<LeakyRepairResult> ExecuteAsync(WorkflowRunContext context, RepairInput input)
		=> Task.FromResult(new LeakyRepairResult { Contact = PrivacySeeds.EMAIL });
}

internal sealed record SendEverythingResult : BaseResult
{
	public IReadOnlyList<string> Answers { get; init; } = [];
}

internal sealed record LeakyRepairResult : BaseResult
{
	public string Contact { get; init; } = string.Empty;
}
