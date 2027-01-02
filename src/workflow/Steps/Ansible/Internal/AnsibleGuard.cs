// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ansible.Internal;

/// <summary>Judges what the options allow. Everything is refused unless a list names it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class AnsibleGuard
{
	public const string SECRET_MARKER = "secret:";

	private const int MOST_OUTPUT = 1024 * 1024;

	public static bool IsValid(AnsibleStepOptions options) =>
		options.ApiPrefix is { Length: > 1 } prefix && prefix[^1] == '/' && prefix[0] != '/'
		&& prefix[..^1].Split('/').All(static part => part.Length > 0 && part is not ("." or "..")
			&& part.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'))
		&& options.AllowedExtraVariables.Concat(options.AllowedLimits).All(static entry => !string.IsNullOrWhiteSpace(entry) && entry != "*")
		&& options.SecretExtraVariables.Values.All(static variables => variables.All(static entry =>
			!string.IsNullOrWhiteSpace(entry.Key) && entry.Value.StartsWith(SECRET_MARKER, StringComparison.Ordinal)))
		&& options.MaxOutputLength is > 0 and <= MOST_OUTPUT;

	public static StepFailureException Refused(string message) =>
		new(message, new FailureDetails(nameof(StepFailureException), message, isNonRetriable: true));

	public static void Launch(AnsibleStepOptions options, string step, AnsibleLaunchRequestV1 request, bool workflow)
	{
		IList<int> templates = workflow ? options.AllowedWorkflowTemplateIds : options.AllowedJobTemplateIds;
		if (!templates.Contains(request.TemplateId))
		{
			throw Refused($"{step}: the template {request.TemplateId} is not allowed.");
		}

		if (request.Limit is null)
		{
			if (!options.TemplatesWithoutLimit.Contains(request.TemplateId))
			{
				throw Refused($"{step}: a limit from AllowedLimits is needed, since the template {request.TemplateId} is not in TemplatesWithoutLimit.");
			}
		}
		else if (!options.AllowedLimits.Contains(request.Limit, StringComparer.Ordinal))
		{
			throw Refused($"{step}: the limit is not in AllowedLimits.");
		}

		foreach (string name in request.ExtraVariables?.Keys ?? [])
		{
			// Without regard to case, so that no spelling of a secret variable gets through
			if (options.SecretExtraVariables.TryGetValue(request.TemplateId, out IDictionary<string, string>? secret)
				&& secret.Keys.Contains(name, StringComparer.OrdinalIgnoreCase))
			{
				throw Refused($"{step}: an extra variable of the request is one the host marked secret.");
			}

			if (!options.AllowedExtraVariables.Contains(name, StringComparer.Ordinal))
			{
				throw Refused($"{step}: an extra variable is not in AllowedExtraVariables.");
			}
		}
	}
}
