// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Engine;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Implements the Slack, Teams and webhook steps.
/// </summary>
/// <remarks>
/// <para>
/// A send looks its channel or connection name up inside the step and answers <see langword="false"/>, which means not
/// sent, when there is none. The answer of a service is passed on.
/// </para>
/// <para>
/// A channel without a registered service fails with an <see cref="InvalidOperationException"/> that names it. An
/// exception of a service, a connection or the contact resolver is replaced by a
/// <see cref="NotificationFailedException"/>.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class OpsRotaPlusChannelSteps(
	IServiceProvider services,
	IOpsRotaPlusContactResolver contacts,
	WebhookConnectionSender webhooks,
	IOptions<OpsRotaPlusStepsOptions> options) :
	IOpsRotaPlusSlackNotificationSteps,
	IOpsRotaPlusTeamsNotificationSteps,
	IOpsRotaPlusWebhookNotificationSteps
{
	private readonly OpsRotaPlusStepsOptions _options = options.Value;

	/// <inheritdoc/>
	public Task<bool> SendSlackMessageToUserAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default)
		=> SendSlackAsync(() => ResolveAsync(false, userId, NotificationType.Slack, cancellationToken), message, $"user {userId}", cancellationToken);

	/// <inheritdoc/>
	public Task<bool> SendSlackMessageToGroupAsync(Guid groupId, MaskedText message, CancellationToken cancellationToken = default)
		=> SendSlackAsync(() => ResolveAsync(true, groupId, NotificationType.Slack, cancellationToken), message, $"group {groupId}", cancellationToken);

	/// <inheritdoc/>
	public Task<bool> SendSlackMessageToTargetAsync(string targetName, MaskedText message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(targetName);

		return SendSlackAsync(
			() => Task.FromResult(_options.SlackChannels.TryGetValue(targetName, out string? channelId) ? channelId : null),
			message,
			$"target {targetName}",
			cancellationToken);
	}

	/// <inheritdoc/>
	public Task<bool> SendTeamsMessageToUserAsync(Guid userId, MaskedText message, CancellationToken cancellationToken = default)
		=> SendTeamsAsync(() => ResolveAsync(false, userId, NotificationType.MicrosoftTeams, cancellationToken), message, $"user {userId}", cancellationToken);

	/// <inheritdoc/>
	public Task<bool> SendTeamsMessageToGroupAsync(Guid groupId, MaskedText message, CancellationToken cancellationToken = default)
		=> SendTeamsAsync(() => ResolveAsync(true, groupId, NotificationType.MicrosoftTeams, cancellationToken), message, $"group {groupId}", cancellationToken);

	/// <inheritdoc/>
	public Task<bool> SendTeamsMessageToTargetAsync(string targetName, MaskedText message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(targetName);

		return SendTeamsAsync(() => Task.FromResult<string?>(targetName), message, $"target {targetName}", cancellationToken);
	}

	/// <inheritdoc/>
	public async Task<bool> SendWebhookToUserAsync(Guid userId, MaskedText payload, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(payload);
		string? name = await ResolveAsync(false, userId, NotificationType.Webhook, cancellationToken).ConfigureAwait(false);

		return name is not null
			&& await webhooks.SendAsync(name, payload.Value, context?.StepName, $"user {userId}", cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<bool> SendWebhookToGroupAsync(Guid groupId, MaskedText payload, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(payload);
		string? name = await ResolveAsync(true, groupId, NotificationType.Webhook, cancellationToken).ConfigureAwait(false);

		return name is not null
			&& await webhooks.SendAsync(name, payload.Value, context?.StepName, $"group {groupId}", cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task<bool> SendWebhookToConnectionAsync(string connectionName, MaskedText payload, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);
		ArgumentNullException.ThrowIfNull(payload);

		return webhooks.SendAsync(connectionName, payload.Value, context?.StepName, "a direct send", cancellationToken);
	}

	private Task<string?> ResolveAsync(bool group, Guid id, NotificationType channel, CancellationToken cancellationToken)
		=> NotificationCall.RunAsync(
			$"{channel} contact resolver {contacts.GetType().Name}",
			$"{(group ? "group" : "user")} {id}",
			() => group
				? contacts.ResolveGroupAddressAsync(id, channel, cancellationToken)
				: contacts.ResolveUserAddressAsync(id, channel, cancellationToken),
			cancellationToken);

	private Task<bool> SendSlackAsync(Func<Task<string?>> channelId, MaskedText message, string subject, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(message);

		return SendAsync<IOpsRotaPlusSlackNotificationService>(
			NotificationType.Slack,
			_options.SlackServiceKey,
			channelId,
			(service, address) => service.SendSlackMessageAsync(address, message.Value, cancellationToken),
			subject,
			cancellationToken);
	}

	private Task<bool> SendTeamsAsync(Func<Task<string?>> channelKey, MaskedText message, string subject, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(message);

		return SendAsync<IOpsRotaPlusTeamsNotificationService>(
			NotificationType.MicrosoftTeams,
			_options.TeamsServiceKey,
			channelKey,
			(service, address) => service.SendTeamsMessageAsync(address, message.Value, cancellationToken),
			subject,
			cancellationToken);
	}

	private async Task<bool> SendAsync<TService>(
		NotificationType channel,
		string? serviceKey,
		Func<Task<string?>> lookup,
		Func<TService, string, Task<bool>> send,
		string subject,
		CancellationToken cancellationToken)
		where TService : class
	{
		TService service = services.GetKeyedService<TService>(serviceKey)
			?? throw new InvalidOperationException($"No service is registered for the {channel} channel.");
		string? address = await lookup().ConfigureAwait(false);

		return address is not null
			&& await NotificationCall.RunAsync(
				$"{channel} provider {service.GetType().Name}",
				subject,
				() => send(service, address),
				cancellationToken).ConfigureAwait(false);
	}
}
