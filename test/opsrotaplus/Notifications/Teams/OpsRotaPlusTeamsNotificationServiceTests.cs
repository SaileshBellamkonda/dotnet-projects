// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusTeamsNotificationService.SendTeamsMessageAsync"/> validates its input, and resolves
/// <see cref="OpsRotaPlusTeamsOptions.ChannelWebhookUrls"/>, before ever reaching the network.
/// </summary>
/// <remarks>
/// Scoped to input validation and channel-resolution only - this repo has no live Teams webhook to send against in
/// CI. Unlike the other OpsRotaPlus channels, the unconfigured-channel case is genuine business logic (a dictionary
/// lookup), not just a format guard, and is fully exercised here without any network double.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusTeamsNotificationServiceTests
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Test-only HttpClient with no requests ever sent; every case exercised here throws before the service reaches it.")]
	private static OpsRotaPlusTeamsNotificationService CreateService(IReadOnlyDictionary<string, string>? channelWebhookUrls)
	{
		HttpClient httpClient = new();
		OpsRotaPlusTeamsOptions options = new() { ChannelWebhookUrls = channelWebhookUrls };

		return new OpsRotaPlusTeamsNotificationService(httpClient, options, NullLogger<OpsRotaPlusTeamsNotificationService>.Instance);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendTeamsMessageAsync_WithAMissingChannelId_ThrowsArgumentException(string? teamsChannelId)
	{
		OpsRotaPlusTeamsNotificationService service = CreateService(new Dictionary<string, string>(StringComparer.Ordinal));

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendTeamsMessageAsync(teamsChannelId!, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendTeamsMessageAsync_WithAMissingMessage_ThrowsArgumentException(string? message)
	{
		OpsRotaPlusTeamsNotificationService service = CreateService(new Dictionary<string, string>(StringComparer.Ordinal));

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendTeamsMessageAsync("oncall-alerts", message!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendTeamsMessageAsync_WithAnUnconfiguredChannel_ThrowsInvalidOperationException()
	{
		OpsRotaPlusTeamsNotificationService service = CreateService(new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["other-channel"] = "https://prod-00.westus.logic.azure.com/workflows/other",
		});

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => service.SendTeamsMessageAsync("oncall-alerts", "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendTeamsMessageAsync_WithANullChannelWebhookUrlsMap_ThrowsInvalidOperationException()
	{
		OpsRotaPlusTeamsNotificationService service = CreateService(channelWebhookUrls: null);

		await Assert.ThrowsAsync<InvalidOperationException>(
			() => service.SendTeamsMessageAsync("oncall-alerts", "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}
}
