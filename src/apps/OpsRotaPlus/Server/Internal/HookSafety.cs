// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api;
using GoldBull.Workflow.Api.Configuration;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>Refuses hook settings with which a delivery would be lost, or could be raised again by whoever saw it once.</summary>
/// <remarks>
/// The receiver validates the shape of a hook. These rules are of this host: its hooks feed the intake and nothing else, and a
/// sender that already has its answer must not be left with a delivery that nothing pages for.
/// </remarks>
internal static class HookSafety
{
	private const int MIN_TOKEN_LENGTH = 32;

	private const int MIN_KEY_LENGTH = 16;

	public static async Task CheckAsync(
		WorkflowApiOptions workflowApi,
		IConfiguration configuration,
		SecretSettings secrets,
		bool isDevelopment,
		CancellationToken cancellationToken = default)
	{
		if (workflowApi.Webhooks.Count == 0)
		{
			throw new InvalidOperationException($"{WorkflowApiOptions.SECTION_NAME}:Webhooks holds no hook, so the service would take no delivery.");
		}

		HashSet<string> sources = new(
			configuration.GetSection($"{HostSettings.SECTION}:Intake:Sources").GetChildren().Select(static source => source.Key),
			StringComparer.OrdinalIgnoreCase);

		foreach ((string name, WorkflowWebhookOptions hook) in workflowApi.Webhooks)
		{
			string section = $"{WorkflowApiOptions.SECTION_NAME}:Webhooks:{name}";
			Require(hook.Action == WorkflowWebhookAction.Start, section, "Action must be Start.");
			Require(hook.WorkflowName == HostSettings.IntakeWorkflowName, section, $"WorkflowName must be {HostSettings.IntakeWorkflowName}.");
			Require(hook.WorkflowVersion == HostSettings.IntakeWorkflowVersion, section, $"WorkflowVersion must be {HostSettings.IntakeWorkflowVersion}.");
			Require(hook.Input is null, section, "Input must not be set: the intake reads the delivery as it arrived.");
			Require(hook.Filter is null, section, "Filter must not be set: a delivery it drops is answered 202 and never pages.");
			Require(sources.Contains(name), section, $"{HostSettings.SECTION}:Intake:Sources has no source of this name.");
			Require(isDevelopment || !hook.AllowInsecureTransport, section, "AllowInsecureTransport is for Development only: behind a proxy, configure forwarded headers.");
			Require(
				hook.DeduplicationWindow is not null || NamesEachDelivery(hook),
				section,
				"DeduplicationWindow is required: without it a problem that is reported again in the same words is dropped as a duplicate.");

			bool token = Is(hook, "Bearer") || Is(hook, "Basic");

			// A Standard Webhooks secret is base64, so its text length says nothing about the key; the receiver judges it.
			int minimum = token ? MIN_TOKEN_LENGTH : Is(hook, "StandardWebhooks") ? 1 : MIN_KEY_LENGTH;
			await CheckSecretAsync(secrets, $"{section}:Secret", hook.Secret, minimum, cancellationToken).ConfigureAwait(false);
			if (hook.PreviousSecret is { } previous)
			{
				await CheckSecretAsync(secrets, $"{section}:PreviousSecret", previous, minimum, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	// The key of these holds a message id or the signed time, so the same words later are another delivery.
	private static bool NamesEachDelivery(WorkflowWebhookOptions hook) =>
		Is(hook, "StandardWebhooks") || (Is(hook, "HmacHeader") && hook.Hmac?.SignedContent.Contains("{timestamp}", StringComparison.Ordinal) == true);

	private static bool Is(WorkflowWebhookOptions hook, string scheme) => string.Equals(hook.Scheme, scheme, StringComparison.OrdinalIgnoreCase);

	// The receiver ignores a secret that is too short and answers 401, so it is refused here, where somebody sees it.
	private static async Task CheckSecretAsync(SecretSettings secrets, string path, string reference, int minimum, CancellationToken cancellationToken)
	{
		string secret = await secrets.ResolveAsync(path, reference, cancellationToken).ConfigureAwait(false);
		if (secret.Length < minimum)
		{
			throw new InvalidOperationException($"{path} is shorter than {minimum.ToString(CultureInfo.InvariantCulture)} characters, so the receiver would refuse every delivery.");
		}
	}

	private static void Require([DoesNotReturnIf(false)] bool condition, string section, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException($"{section}: {message}");
		}
	}
}
