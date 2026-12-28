// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Runs the send contract against the MailKit steps of <c>AddMailKitEmailSteps</c>.</summary>
public sealed class MailKitEmailSenderContractTests : EmailSenderContractTests
{
	/// <inheritdoc/>
	protected override bool DeliversToTheOthersWhenARecipientIsRefused => false;

	/// <inheritdoc/>
	protected override bool NamesARecipientOnceForEachList => false;

	/// <inheritdoc/>
	protected override void AddEmailSteps(IWorkflowWorkerBuilder builder) => builder.AddMailKitEmailSteps();
}
