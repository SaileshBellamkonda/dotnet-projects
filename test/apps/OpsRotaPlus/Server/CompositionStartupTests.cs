// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Notifications;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>Each adapter section registers the service of its channel, with its secrets read by reference.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CompositionStartupTests
{
	private const string SECRET = "secret:config:TestSecrets:SmtpPassword";

	// The required settings of each adapter, as its options validator names them. Invented values.
	public static TheoryData<string, Type, string[]> Adapters() => new()
	{
		{ "Gmail", typeof(IOpsRotaPlusEmailNotificationService), ["ServiceAccountEmail=sa@example.test", "SenderEmail=oncall@example.test", "PrivateKey=secret:config:TestSecrets:PrivateKey"] },
		{ "Outlook", typeof(IOpsRotaPlusEmailNotificationService), ["TenantId=11111111-2222-3333-4444-555555555555", "ClientId=11111111-2222-3333-4444-555555555555", "SenderUserPrincipalName=oncall@example.test", "ClientSecret=" + SECRET] },
		{ "Smtp", typeof(IOpsRotaPlusEmailNotificationService), ["Host=smtp.example.test", "FromAddress=oncall@example.test"] },
		{ "Twilio", typeof(IOpsRotaPlusSmsNotificationService), ["AccountSid=AC00000000000000000000000000000000", "FromPhoneNumber=+14155550100", "AuthToken=" + SECRET] },
		{ "Telnyx", typeof(IOpsRotaPlusSmsNotificationService), ["ApiKey=" + SECRET, "FromPhoneNumber=+14155550100", "ConnectionId=invented", "WebhookUrl=https://voice.example.test/telnyx"] },
		{ "Vonage", typeof(IOpsRotaPlusSmsNotificationService), ["ApiKey=invented", "ApiSecret=" + SECRET, "ApplicationId=11111111-2222-3333-4444-555555555555", "ApplicationPrivateKey=" + SECRET, "FromPhoneNumber=+14155550100"] },
		{ "Plivo", typeof(IOpsRotaPlusSmsNotificationService), ["AuthId=invented", "AuthToken=" + SECRET, "FromPhoneNumber=+14155550100", "AnswerUrl=https://voice.example.test/plivo"] },
		{ "Sinch", typeof(IOpsRotaPlusSmsNotificationService), ["ProjectId=invented", "KeyId=invented", "KeySecret=" + SECRET, "ApplicationKey=invented", "ApplicationSecret=" + SECRET, "FromPhoneNumber=+14155550100"] },
		{ "AzureNotificationHubs", typeof(IOpsRotaPlusPushNotificationService), ["HubName=oncall", "ConnectionString=secret:config:TestSecrets:HubConnection"] },
		{ "Slack", typeof(IOpsRotaPlusSlackNotificationService), ["BotToken=" + SECRET] },
		{ "Teams", typeof(IOpsRotaPlusTeamsNotificationService), ["ChannelWebhookUrls:ops=secret:config:TestSecrets:TeamsUrl"] },
		{ "Webhook", typeof(IOpsRotaPlusWebhookNotificationService), ["RequireHttps=true"] },
	};

	[Theory]
	[MemberData(nameof(Adapters))]
	public void AnAdapterSection_RegistersItsChannel(string adapter, Type service, string[] values)
	{
		ArgumentNullException.ThrowIfNull(values);
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		foreach (string key in settings.Keys.Where(static key => key.StartsWith("OpsRotaPlus:Notifications:", StringComparison.Ordinal)).ToArray())
		{
			settings.Remove(key);
		}

		settings["TestSecrets:PrivateKey"] = "-----BEGIN PRIVATE KEY-----\ninvented\n-----END PRIVATE KEY-----";
		settings["TestSecrets:HubConnection"] = "Endpoint=sb://invented.servicebus.windows.net/;SharedAccessKeyName=invented;SharedAccessKey=aW52ZW50ZWQ=";
		settings["TestSecrets:TeamsUrl"] = "https://teams.example.test/webhook/invented";
		foreach (string value in values)
		{
			string[] parts = value.Split('=', 2);
			settings[$"OpsRotaPlus:Notifications:{adapter}:{parts[0]}"] = parts[1];
		}

		// Only the email and webhook adapters can serve the fallback channel of the baseline.
		settings.Remove("OpsRotaPlus:Escalation:FallbackGroupId");
		settings.Remove("OpsRotaPlus:Escalation:FallbackChannels:0");
		settings["OpsRotaPlus:Escalation:AllowNoFallbackGroup"] = "true";
		using ServerFactory factory = new(settings);

		Assert.Contains(service, RegisteredChannels(factory));
	}

	// Asking the container whether a service is registered does not build the vendor client, which would read the invented key.
	private static IEnumerable<Type> RegisteredChannels(ServerFactory factory)
	{
		IServiceProviderIsService registrations = factory.Services.GetRequiredService<IServiceProviderIsService>();
		Type[] channels =
		[
			typeof(IOpsRotaPlusEmailNotificationService), typeof(IOpsRotaPlusSmsNotificationService), typeof(IOpsRotaPlusPushNotificationService),
			typeof(IOpsRotaPlusSlackNotificationService), typeof(IOpsRotaPlusTeamsNotificationService), typeof(IOpsRotaPlusWebhookNotificationService),
		];
		return channels.Where(registrations.IsService);
	}
}
