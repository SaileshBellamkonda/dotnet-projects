// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>What <c>Webhook/Send</c> refuses, most of it before anything is sent, and how it fails on an answer outside the 2xx range.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WebhookSendRefusalTests
{
	[Theory]
	[InlineData(WebhookSigning.StandardWebhooks)]
	[InlineData(WebhookSigning.GitHub)]
	public async Task AMissingSigningSecret_SendsNothing(WebhookSigning signing)
	{
		using WebhookStepsHost host = new();
		host.Settings.Clear();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.SendAsync(WebhookStepsHost.Request(signing))).ConfigureAwait(true);

		Assert.Contains("SigningSecret", failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.Sent);
	}

	// The redactor takes out referenced values only, so a literal secret could leave in the text of a service.
	[Theory]
	[InlineData(WebhookSigning.StandardWebhooks, WebhookStepsHost.STANDARD_SECRET)]
	[InlineData(WebhookSigning.GitHub, WebhookStepsHost.GITHUB_SECRET)]
	public async Task ASigningSecretThatIsNoReference_SendsNothing(WebhookSigning signing, string literal)
	{
		using WebhookStepsHost host = new();
		host.Settings["SigningSecret"] = literal;

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.SendAsync(WebhookStepsHost.Request(signing))).ConfigureAwait(true);

		Assert.Contains("SigningSecret", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(literal, failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(host.Sent);
	}

	[Fact]
	public async Task ASecretReferenceThatResolvesToNothing_SendsNothing()
	{
		using WebhookStepsHost host = new();
		host.Settings["SigningSecret"] = "secret:config:Keys:missing";

		ConnectionException failure = await WebhookStepsHost.FailsWithAsync<ConnectionException>(() => host.SendAsync(WebhookStepsHost.Request())).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, failure.Reason);
		Assert.Empty(host.Sent);
	}

	// A Standard Webhooks secret is the base64 of the key.
	[Fact]
	public async Task ASecretThatIsNoBase64Key_SendsNothing_AndIsNotQuoted()
	{
		using WebhookStepsHost host = new("not*base64*secret");

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.SendAsync(WebhookStepsHost.Request())).ConfigureAwait(true);

		Assert.DoesNotContain("not*base64*secret", failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData("//evil.example.test/hooks")]
	[InlineData("https://evil.example.test/hooks")]
	[InlineData("../hooks")]
	[InlineData("hooks/%2e%2e/admin")]
	[InlineData("hooks\\admin")]
	public async Task ARefusedPath_SendsNothing(string path)
	{
		using WebhookStepsHost host = new();

		ConnectionException failure = await WebhookStepsHost.FailsWithAsync<ConnectionException>(() => host.SendAsync(WebhookStepsHost.Request(path: path))).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.RequestRefused, failure.Reason);
		Assert.Empty(host.Sent);
	}

	// The connection type belongs to other steps and names no allowed step, so it refuses this one.
	[Fact]
	public async Task AGuardedConnection_SendsNothing()
	{
		using WebhookStepsHost host = new() { OwnerStepPrefixes = ["Other/"] };

		ConnectionException failure = await WebhookStepsHost.FailsWithAsync<ConnectionException>(() => host.SendAsync(WebhookStepsHost.Request())).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, failure.Reason);
		Assert.Empty(host.Sent);
	}

	// The message identifier is part of the signed content, which is split at full stops.
	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("order.17")]
	[InlineData("order\r\nX-Injected: 1")]
	public async Task AnUnusableMessageId_SendsNothing(string messageId)
	{
		using WebhookStepsHost host = new();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.SendAsync(WebhookStepsHost.Request(messageId: messageId))).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	// A credential in the input would be kept in the history of the run, and a given signature header would compete with the one the step makes.
	[Theory]
	[InlineData("Authorization", "Bearer abc")]
	[InlineData("webhook-signature", "v1,abc")]
	[InlineData("Webhook-Id", "other")]
	[InlineData("webhook-timestamp", "1")]
	[InlineData("X-Hub-Signature-256", "sha256=abc")]
	[InlineData("X-Tenant", "north\r\nX-Injected: 1")]
	public async Task AHeaderThatMayNotBeGiven_SendsNothing(string name, string value)
	{
		ArgumentNullException.ThrowIfNull(name);

		using WebhookStepsHost host = new();
		WebhookSigning signing = name.StartsWith("X-Hub", StringComparison.Ordinal) ? WebhookSigning.GitHub : WebhookSigning.StandardWebhooks;

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => host.SendAsync(WebhookStepsHost.Request(signing) with { Headers = new Dictionary<string, string> { [name] = value } })).ConfigureAwait(true);

		Assert.Empty(host.Sent);
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.Forbidden, ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.BadRequest, ConnectionFailureReason.Rejected)]
	[InlineData(HttpStatusCode.InternalServerError, ConnectionFailureReason.Rejected)]
	public async Task AnAnswerOutsideTheSuccessRange_FailsTheStep(HttpStatusCode status, ConnectionFailureReason reason)
	{
		using WebhookStepsHost host = new() { Status = status };

		ConnectionException failure = await WebhookStepsHost.FailsWithAsync<ConnectionException>(() => host.SendAsync(WebhookStepsHost.Request())).ConfigureAwait(true);

		Assert.Equal(reason, failure.Reason);
		Assert.Equal((int)status, failure.StatusCode);
		_ = Assert.Single(host.Sent);
	}
}
