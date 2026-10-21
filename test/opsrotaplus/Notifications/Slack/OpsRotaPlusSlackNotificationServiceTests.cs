// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusSlackNotificationService.SendSlackMessageAsync"/> validates its input before ever
/// reaching the Slack Web API.
/// </summary>
/// <remarks>
/// Scoped to input validation only - this repo has no live Slack workspace to send against in CI, so the actual
/// send path is not exercised here. A Refit proxy over an unconnected <see cref="HttpClient"/> does not itself make
/// a network call at construction time, so constructing the service this way is safe for these tests specifically
/// because every case asserted here throws before the service ever calls <c>jsonHttpClient.PostAsync</c>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusSlackNotificationServiceTests
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Test-only HttpClient with no requests ever sent; every case exercised here throws before the service reaches it.")]
	private static OpsRotaPlusSlackNotificationService CreateService()
	{
		HttpClient httpClient = new() { BaseAddress = new Uri("https://slack.example.invalid") };
		IJsonHttpClient jsonHttpClient = SlackJsonClient.On(httpClient);
		OpsRotaPlusSlackOptions options = new() { BotToken = "xoxb-placeholder" };

		return new OpsRotaPlusSlackNotificationService(jsonHttpClient, options, NullLogger<OpsRotaPlusSlackNotificationService>.Instance);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSlackMessageAsync_WithAMissingChannelId_ThrowsArgumentException(string? channelId)
	{
		OpsRotaPlusSlackNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendSlackMessageAsync(channelId!, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendSlackMessageAsync_WithAMissingMessage_ThrowsArgumentException(string? message)
	{
		OpsRotaPlusSlackNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendSlackMessageAsync("C1234567890", message!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}
}
