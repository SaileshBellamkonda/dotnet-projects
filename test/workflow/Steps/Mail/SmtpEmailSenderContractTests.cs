// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Runs the send contract against the <c>SmtpClient</c> steps of <c>AddSmtpEmailSteps</c>.</summary>
public sealed class SmtpEmailSenderContractTests : EmailSenderContractTests
{
	/// <inheritdoc/>
	protected override bool DeliversToTheOthersWhenARecipientIsRefused => true;

	/// <inheritdoc/>
	protected override bool NamesARecipientOnceForEachList => true;

	/// <inheritdoc/>
	protected override void AddEmailSteps(IWorkflowWorkerBuilder builder) => builder.AddSmtpEmailSteps();
}
