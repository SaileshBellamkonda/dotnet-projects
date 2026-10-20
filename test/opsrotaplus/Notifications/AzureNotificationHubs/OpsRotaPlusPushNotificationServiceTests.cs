// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves <see cref="OpsRotaPlusPushNotificationService.SendPushNotificationAsync"/> validates its input before
/// ever reaching the Azure Notification Hubs REST API.
/// </summary>
/// <remarks>
/// Scoped to input validation only - this repo has no live notification hub to send against in CI, so the actual
/// send path is not exercised here. <see cref="NotificationHubClient.CreateClientFromConnectionString(string, string)"/>
/// does not itself make a network call, so constructing the service with a placeholder connection string is safe
/// for these tests specifically because every case asserted here throws before the service ever calls
/// <c>notificationHubClient.SendTemplateNotificationAsync</c>.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class OpsRotaPlusPushNotificationServiceTests
{
	private static OpsRotaPlusPushNotificationService CreateService(HttpMessageHandler? messageHandler = null)
	{
		NotificationHubSettings settings = new();
		if (messageHandler is not null)
		{
			settings.MessageHandler = messageHandler;
		}

		INotificationHubClient notificationHubClient = new NotificationHubClient(
			"Endpoint=sb://placeholder.servicebus.windows.net/;SharedAccessKeyName=placeholder;SharedAccessKey=placeholder",
			"placeholder-hub",
			settings);

		return new OpsRotaPlusPushNotificationService(notificationHubClient, NullLogger<OpsRotaPlusPushNotificationService>.Instance);
	}

	/// <summary>
	/// Records every request the hub client sends and answers with an empty <c>201 Created</c>, so no test reaches the network.
	/// </summary>
	private sealed class RecordingHandler : HttpMessageHandler
	{
		public List<HttpRequestMessage> Requests { get; } = [];

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Requests.Add(request);

			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Created));
		}
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendPushNotificationAsync_WithAMissingRecipientId_ThrowsArgumentException(string? recipientId)
	{
		OpsRotaPlusPushNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendPushNotificationAsync(recipientId!, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("user-1 || user-2")]
	[InlineData("user-1||user-2")]
	[InlineData("user-1|user-2")]
	[InlineData("user-1&&user-2")]
	[InlineData("user-1&user-2")]
	[InlineData("!user-1")]
	[InlineData("(user-1)")]
	[InlineData("user-1)")]
	[InlineData("user 1")]
	[InlineData("user-1\t")]
	[InlineData("user-1\n")]
	[InlineData(" user-1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendPushNotificationAsync_WithARecipientIdThatIsNotASingleTag_ThrowsArgumentExceptionWithoutSending(string recipientId)
	{
		using RecordingHandler handler = new();
		OpsRotaPlusPushNotificationService service = CreateService(handler);

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendPushNotificationAsync(recipientId, "hello", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Empty(handler.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendPushNotificationAsync_WithAnOrdinaryRecipientId_SendsItAsTheOnlyTag()
	{
		using RecordingHandler handler = new();
		OpsRotaPlusPushNotificationService service = CreateService(handler);

		// The stub hub answers with an empty body, so parsing the outcome may fail after the request was sent;
		// what matters here is the request the service produced.
		try
		{
			await service.SendPushNotificationAsync("user-1234567890", "hello", TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
		catch (Exception ex) when (ex is not ArgumentException)
		{
			// Outcome parsing against the empty stub response; not under test.
		}

		HttpRequestMessage request = Assert.Single(handler.Requests);
		Assert.Equal("user-1234567890", Assert.Single(request.Headers.GetValues("ServiceBusNotification-Tags")));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SendPushNotificationAsync_WithAMissingMessage_ThrowsArgumentException(string? message)
	{
		OpsRotaPlusPushNotificationService service = CreateService();

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => service.SendPushNotificationAsync("device-1234", message!, TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}
}
