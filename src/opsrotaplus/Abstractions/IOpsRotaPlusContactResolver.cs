// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Finds the address of a user or a group for a notification channel.
/// </summary>
/// <remarks>
/// <para>
/// Replace this to keep addresses somewhere else. The default implementation reads:
/// </para>
/// <list type="bullet">
/// <item><description><see cref="NotificationType.Email"/>: <see cref="User.Email"/>.</description></item>
/// <item><description><see cref="NotificationType.Sms"/> and <see cref="NotificationType.PhoneCall"/>: <see cref="User.Phone"/>.</description></item>
/// <item><description><see cref="NotificationType.PushNotification"/>: the user metadata key <c>pushRecipientId</c>.</description></item>
/// <item><description><see cref="NotificationType.Slack"/>: the user or group metadata key <c>slackChannelId</c>.</description></item>
/// <item><description><see cref="NotificationType.MicrosoftTeams"/>: the user or group metadata key <c>teamsChannelKey</c>.</description></item>
/// <item><description><see cref="NotificationType.Webhook"/>: the user or group metadata key <c>webhookConnection</c>, which names a
/// workflow connection. It is a name, never a URL; no URL is kept in metadata.</description></item>
/// </list>
/// <para>
/// A group has an address for Slack, Teams and webhooks only. An answered address goes to the provider and nowhere else:
/// never into a log, an exception, a step output or an alert event.
/// </para>
/// </remarks>
public interface IOpsRotaPlusContactResolver
{
	/// <summary>
	/// Finds the address of a user.
	/// </summary>
	/// <param name="userId">The <see cref="User.Id"/>.</param>
	/// <param name="channel">The channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the address, or <see langword="null"/> when the user is unknown or inactive or has none for the channel.</returns>
	Task<string?> ResolveUserAddressAsync(Guid userId, NotificationType channel, CancellationToken cancellationToken = default);

	/// <summary>
	/// Finds the address of a group.
	/// </summary>
	/// <param name="groupId">The <see cref="Group.Id"/>.</param>
	/// <param name="channel">The channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the address, or <see langword="null"/> when the group is unknown or inactive or has none for the channel.</returns>
	Task<string?> ResolveGroupAddressAsync(Guid groupId, NotificationType channel, CancellationToken cancellationToken = default);
}
