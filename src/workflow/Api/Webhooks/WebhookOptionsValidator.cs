// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Json.JmesPath;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>
/// Refuses an invalid webhook configuration, as far as it can be judged without the services of the host.
/// </summary>
/// <remarks>
/// A message names the hook and the setting, never a secret value. Whether the scheme exists and which headers it protects
/// is judged by <see cref="WebhookHooks"/>, which sees the registered schemes.
/// </remarks>
internal static class WebhookOptionsValidator
{
	/// <summary>The header that no hook may copy, whatever its scheme.</summary>
	private static readonly string[] s_credentialHeaders = ["Authorization", "Proxy-Authorization", "Cookie"];

	/// <summary>
	/// The widest tolerance. A signed time only has to cover the difference of the clocks and the way to the receiver, and a
	/// captured delivery can be sent again for as long as it.
	/// </summary>
	private static readonly TimeSpan s_maxTolerance = TimeSpan.FromHours(1);

	/// <summary>Validates every configured hook.</summary>
	/// <param name="options">The API options.</param>
	/// <exception cref="InvalidOperationException">A hook is invalid.</exception>
	public static void Validate(WorkflowApiOptions options)
	{
		foreach ((string name, WorkflowWebhookOptions hook) in options.Webhooks)
		{
			string section = $"{WorkflowApiOptions.SECTION_NAME}:Webhooks:{name}";
			Require(IsValidName(name), section, "the name of a hook has 1 to 64 ASCII letters, digits, '.', '_' or '-'.");
			Require(hook is not null, section, "has no settings.");
			Require(options.TaskHubs.Keys.Contains(hook.TaskHub, StringComparer.Ordinal), section, "TaskHub must name a configured task hub.");
			Require(!string.IsNullOrWhiteSpace(hook.Scheme), section, "Scheme is required.");
			Require(IsSecretReference(hook.Secret), section, "Secret must be a 'secret:<scheme>:<reference>' value.");
			Require(hook.PreviousSecret is null || IsSecretReference(hook.PreviousSecret), section, "PreviousSecret must be a 'secret:<scheme>:<reference>' value.");
			ValidateAction(section, hook);
			ValidateLimits(section, hook);
			ValidateScheme(section, hook);
			ValidateHeaders(section, hook);
		}
	}

	private static bool IsValidName(string name)
	{
		try
		{
			// The hook names the secret definition, so it follows the rule of a connection name.
			_ = new ConnectionDefinition { Name = name, Type = WebhookHooks.SECRET_TYPE };
			return true;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	// As the connection secrets read it: the marker, a scheme and a reference, none of them empty.
	private static bool IsSecretReference(string? value)
		=> value?.Split(':', 3) is ["secret", { Length: > 0 }, { Length: > 0 }];

	private static void ValidateAction(string section, WorkflowWebhookOptions hook)
	{
		Require(Enum.IsDefined(hook.Action), section, "Action must be Start or RaiseEvent.");
		Require(!string.IsNullOrWhiteSpace(hook.WorkflowName), section, "WorkflowName is required.");
		Require(
			hook.WorkflowName is not (WorkflowConstants.WORKFLOW_EVENT_RELAY_NAME or WorkflowConstants.WORKFLOW_ENTITY_CALL_NAME)
				&& !WorkflowEndpoints.IsConnectorTestName(hook.WorkflowName),
			section,
			"WorkflowName must not be a built-in engine workflow.");

		if (hook.Action == WorkflowWebhookAction.RaiseEvent)
		{
			Require(!string.IsNullOrWhiteSpace(hook.EventName), section, "EventName is required for RaiseEvent.");
			Require(!string.IsNullOrWhiteSpace(hook.InstanceIdExpression), section, "InstanceIdExpression is required for RaiseEvent.");
		}
		else
		{
			Require(hook.EventName is null, section, "EventName is only for RaiseEvent.");
			Require(hook.InstanceIdExpression is null, section, "InstanceIdExpression is only for RaiseEvent.");
		}

		ValidateExpression(section, nameof(hook.Filter), hook.Filter);
		ValidateExpression(section, nameof(hook.Input), hook.Input);
		ValidateExpression(section, nameof(hook.InstanceIdExpression), hook.InstanceIdExpression);
	}

	private static void ValidateExpression(string section, string setting, string? expression)
	{
		if (expression is null)
		{
			return;
		}

		try
		{
			_ = JmesPathExpression.Parse(expression);
		}
		catch (JmesPathException exception)
		{
			throw new InvalidOperationException($"{section}: {setting} is not a valid JMESPath expression.", exception);
		}
	}

	private static void ValidateLimits(string section, WorkflowWebhookOptions hook)
	{
		Require(hook.Tolerance > TimeSpan.Zero && hook.Tolerance <= s_maxTolerance, section, "Tolerance must be above zero and at most one hour.");
		Require(
			hook.MaxBodyBytes is > 0 and <= WorkflowWebhookOptions.HARD_MAX_BODY_BYTES,
			section,
			$"MaxBodyBytes must be above zero and at most {WorkflowWebhookOptions.HARD_MAX_BODY_BYTES.ToString(CultureInfo.InvariantCulture)}.");
		Require(hook.FairnessKey is not { Length: > WorkflowLimitConstants.MAX_FAIRNESS_KEY_LENGTH }, section, "FairnessKey must be at most 200 characters.");
		Require(hook.MaxStartAttempts is >= 1 and <= 10, section, "MaxStartAttempts must be from 1 to 10.");
		Require(hook.DeduplicationWindow is not { } window || window > TimeSpan.Zero, section, "DeduplicationWindow must be above zero.");
	}

	private static void ValidateScheme(string section, WorkflowWebhookOptions hook)
	{
		if (string.Equals(hook.Scheme, BasicWebhookSignatureScheme.SCHEME_NAME, StringComparison.OrdinalIgnoreCase))
		{
			Require(!string.IsNullOrEmpty(hook.UserName) && !hook.UserName.Contains(':', StringComparison.Ordinal), section, "UserName is required for Basic and holds no ':'.");
		}

		if (string.Equals(hook.Scheme, HmacHeaderWebhookSignatureScheme.SCHEME_NAME, StringComparison.OrdinalIgnoreCase))
		{
			Require(hook.Hmac is not null, section, "Hmac is required for HmacHeader.");
		}

		if (hook.Hmac is not { } hmac)
		{
			return;
		}

		Require(!string.IsNullOrWhiteSpace(hmac.Header), section, "Hmac:Header is required.");
		Require(Enum.IsDefined(hmac.Algorithm), section, "Hmac:Algorithm is unknown.");
		Require(Enum.IsDefined(hmac.Encoding), section, "Hmac:Encoding is unknown.");
		Require(hmac.Prefix is not null, section, "Hmac:Prefix must not be null.");
		Require(IsValidSignedContent(hmac.SignedContent), section, "Hmac:SignedContent must hold exactly one {body} and no other placeholder than {timestamp}.");

		bool signsTime = hmac.SignedContent.Contains("{timestamp}", StringComparison.Ordinal);
		Require(!signsTime || !string.IsNullOrWhiteSpace(hmac.TimestampHeader), section, "Hmac:TimestampHeader is required when SignedContent holds {timestamp}.");
		Require(signsTime || hmac.TimestampHeader is null, section, "Hmac:TimestampHeader is not signed: SignedContent must hold {timestamp}.");
	}

	private static bool IsValidSignedContent(string? content)
	{
		if (content is null)
		{
			return false;
		}

		string[] parts = content.Split("{body}");
		return parts.Length == 2
			&& parts.All(static part =>
			{
				string rest = part.Replace("{timestamp}", string.Empty, StringComparison.Ordinal);
				return !rest.Contains('{', StringComparison.Ordinal) && !rest.Contains('}', StringComparison.Ordinal);
			});
	}

	private static void ValidateHeaders(string section, WorkflowWebhookOptions hook)
	{
		Require(hook.AllowedHeaders is not null && hook.AllowedHeaders.All(static header => !string.IsNullOrWhiteSpace(header)), section, "AllowedHeaders must hold header names.");

		foreach (string header in hook.AllowedHeaders)
		{
			Require(
				!s_credentialHeaders.Contains(header, StringComparer.OrdinalIgnoreCase)
					&& !string.Equals(header, hook.Hmac?.Header, StringComparison.OrdinalIgnoreCase),
				section,
				$"AllowedHeaders must not name '{header}', which carries a secret or a signature.");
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
