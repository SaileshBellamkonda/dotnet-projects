// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>What the host validates at start so that <see cref="WebhookStartCheck"/> runs. It has nothing to set.</summary>
internal sealed class WebhookStartOptions;

/// <summary>Stops a host with hooks that cannot be served, whether or not it maps their route.</summary>
/// <param name="services">The services of the host.</param>
internal sealed class WebhookStartCheck(IServiceProvider services) : IValidateOptions<WebhookStartOptions>
{
	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, WebhookStartOptions options)
	{
		_ = services.GetRequiredService<WebhookHooks>();
		return ValidateOptionsResult.Success;
	}
}
