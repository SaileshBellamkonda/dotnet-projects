// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.OpsRotaPlus.Notifications;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>Registers the notification adapters whose sections are present under <c>OpsRotaPlus:Notifications</c>.</summary>
/// <remarks>
/// The adapters register with "first one wins", so two sections for one channel would leave pages going through whichever
/// came first. That is refused, as is a host with no adapter at all.
/// </remarks>
internal static class NotificationAdapters
{
	public const string SECTION = "OpsRotaPlus:Notifications";

	private static readonly string[][] s_oneOfEach =
	[
		["Smtp", "Gmail", "Outlook"],
		["Twilio", "Telnyx", "Vonage", "Plivo", "Sinch"],
	];

	private static readonly string[] s_names = [.. s_oneOfEach.SelectMany(static names => names), "AzureNotificationHubs", "Slack", "Teams", "Webhook"];

	public static async Task AddNotificationAdaptersAsync(this IServiceCollection services, IConfiguration configuration, SecretSettings secrets, CancellationToken cancellationToken = default)
	{
		IConfigurationSection notifications = configuration.GetSection(SECTION);
		IConfigurationSection[] sections = [.. notifications.GetChildren()];

		if (sections.FirstOrDefault(section => !s_names.Contains(section.Key, StringComparer.OrdinalIgnoreCase)) is { } unknown)
		{
			throw new InvalidOperationException($"{unknown.Path} names no adapter. The adapters are {string.Join(", ", s_names)}.");
		}

		if (sections.Length == 0)
		{
			throw new InvalidOperationException($"{SECTION} is empty, so nobody could be paged. Configure an adapter: {string.Join(", ", s_names)}.");
		}

		foreach (string[] names in s_oneOfEach)
		{
			string[] present = [.. sections.Select(static section => section.Key).Where(key => names.Contains(key, StringComparer.OrdinalIgnoreCase))];
			if (present.Length > 1)
			{
				throw new InvalidOperationException($"{SECTION} holds {string.Join(" and ", present)}, which serve the same channel. Keep one.");
			}
		}

		foreach (IConfigurationSection section in sections)
		{
			Task<string?> SecretAsync(string key) => secrets.ReadAsync(section.GetSection(key), cancellationToken);

			switch (s_names.First(name => string.Equals(name, section.Key, StringComparison.OrdinalIgnoreCase)))
			{
				case "Smtp":
					string? password = await SecretAsync("Password").ConfigureAwait(false);
					services.Configure<OpsRotaPlusSmtpOptions>(options =>
					{
						options.Host = section["Host"];
						options.Port = section.GetValue("Port", options.Port);
						options.UseSsl = section.GetValue("UseSsl", options.UseSsl);
						options.FromAddress = section["FromAddress"];
						options.Credential = section["UserName"] is { Length: > 0 } user ? new NetworkCredential(user, password) : null;
					});
					services.AddOpsRotaPlusSmtp();
					break;
				case "Gmail":
					string? privateKey = await SecretAsync(nameof(OpsRotaPlusGmailOptions.PrivateKey)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusGmailOptions>(options =>
					{
						options.ServiceAccountEmail = section[nameof(options.ServiceAccountEmail)];
						options.SenderEmail = section[nameof(options.SenderEmail)];
						options.PrivateKey = privateKey;
					});
					services.AddOpsRotaPlusGmail();
					break;
				case "Outlook":
					string? clientSecret = await SecretAsync(nameof(OpsRotaPlusOutlookOptions.ClientSecret)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusOutlookOptions>(options =>
					{
						options.TenantId = section[nameof(options.TenantId)];
						options.ClientId = section[nameof(options.ClientId)];
						options.SenderUserPrincipalName = section[nameof(options.SenderUserPrincipalName)];
						options.ClientSecret = clientSecret;
					});
					services.AddOpsRotaPlusOutlook();
					break;
				case "Twilio":
					string? authToken = await SecretAsync(nameof(OpsRotaPlusTwilioOptions.AuthToken)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusTwilioOptions>(options =>
					{
						options.AccountSid = section[nameof(options.AccountSid)];
						options.FromPhoneNumber = section[nameof(options.FromPhoneNumber)];
						options.AuthToken = authToken;
					});
					services.AddOpsRotaPlusTwilio();
					break;
				case "Telnyx":
					string? apiKey = await SecretAsync(nameof(OpsRotaPlusTelnyxOptions.ApiKey)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusTelnyxOptions>(options =>
					{
						section.Bind(options);
						options.ApiKey = apiKey;
					});
					services.AddOpsRotaPlusTelnyx();
					break;
				case "Vonage":
					string? apiSecret = await SecretAsync(nameof(OpsRotaPlusVonageOptions.ApiSecret)).ConfigureAwait(false);
					string? applicationKey = await SecretAsync(nameof(OpsRotaPlusVonageOptions.ApplicationPrivateKey)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusVonageOptions>(options =>
					{
						section.Bind(options);
						options.ApiSecret = apiSecret;
						options.ApplicationPrivateKey = applicationKey;
					});
					services.AddOpsRotaPlusVonage();
					break;
				case "Plivo":
					string? plivoToken = await SecretAsync(nameof(OpsRotaPlusPlivoOptions.AuthToken)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusPlivoOptions>(options =>
					{
						section.Bind(options);
						options.AuthToken = plivoToken;
					});
					services.AddOpsRotaPlusPlivo();
					break;
				case "Sinch":
					string? keySecret = await SecretAsync(nameof(OpsRotaPlusSinchOptions.KeySecret)).ConfigureAwait(false);
					string? applicationSecret = await SecretAsync(nameof(OpsRotaPlusSinchOptions.ApplicationSecret)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusSinchOptions>(options =>
					{
						section.Bind(options);
						options.KeySecret = keySecret;
						options.ApplicationSecret = applicationSecret;
					});
					services.AddOpsRotaPlusSinch();
					break;
				case "AzureNotificationHubs":
					string? hubConnection = await SecretAsync(nameof(OpsRotaPlusAzureNotificationHubsOptions.ConnectionString)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusAzureNotificationHubsOptions>(options =>
					{
						options.HubName = section[nameof(options.HubName)];
						options.ConnectionString = hubConnection;
					});
					services.AddOpsRotaPlusAzureNotificationHubs();
					break;
				case "Slack":
					string? botToken = await SecretAsync(nameof(OpsRotaPlusSlackOptions.BotToken)).ConfigureAwait(false);
					services.Configure<OpsRotaPlusSlackOptions>(options => options.BotToken = botToken);
					services.AddOpsRotaPlusSlack();
					break;
				case "Teams":
					Dictionary<string, string> urls = new(StringComparer.OrdinalIgnoreCase);
					foreach (IConfigurationSection channel in section.GetSection(nameof(OpsRotaPlusTeamsOptions.ChannelWebhookUrls)).GetChildren())
					{
						// The address of a Teams webhook carries its token.
						urls[channel.Key] = await secrets.ReadAsync(channel, cancellationToken).ConfigureAwait(false) ?? string.Empty;
					}

					services.Configure<OpsRotaPlusTeamsOptions>(options => options.ChannelWebhookUrls = urls);
					services.AddOpsRotaPlusTeams();
					break;
				default:
					services.AddOpsRotaPlusWebhook(configure: section.Bind);
					break;
			}
		}
	}
}
