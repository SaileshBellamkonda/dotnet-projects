// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// Refuses a <see cref="WorkflowApiClientOptions.RequestTimeout"/> or <see cref="WorkflowApiClientOptions.LongRequestTimeout"/>
/// that no client accepts, naming the setting that holds it.
/// </summary>
internal sealed class WorkflowApiClientOptionsValidator : IValidateOptions<WorkflowApiClientOptions>
{
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, WorkflowApiClientOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];

		if (!WorkflowApiClientOptions.IsValidRequestTimeout(options.RequestTimeout))
		{
			failures.Add(string.Create(
				CultureInfo.InvariantCulture,
				$"{WorkflowApiClientOptions.SECTION_NAME}:{nameof(WorkflowApiClientOptions.RequestTimeout)} must be more than zero and at most {WorkflowApiClientOptions.MaximumRequestTimeout.TotalMinutes} minutes."));
		}

		if (!WorkflowApiClientOptions.IsValidLongRequestTimeout(options.LongRequestTimeout))
		{
			failures.Add(string.Create(
				CultureInfo.InvariantCulture,
				$"{WorkflowApiClientOptions.SECTION_NAME}:{nameof(WorkflowApiClientOptions.LongRequestTimeout)} must be more than zero and at most {WorkflowApiClientOptions.MaximumLongRequestTimeout.TotalMinutes} minutes."));
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
