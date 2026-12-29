// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo;

/// <summary>One chat service of the demo: where its cards go and which of its users are demo users.</summary>
internal sealed record DemoChatProviderOptions
{
	/// <summary>Gets the name of the connection that posts the cards and proves the clicks.</summary>
	/// <value>A key of the <c>Connections</c> section.</value>
	public required string Connection { get; init; }

	/// <summary>Gets the one tenant whose users may decide: the workspace of Slack or the Microsoft Entra tenant of Teams.</summary>
	/// <value>Never blank.</value>
	public required string TenantId { get; init; }

	/// <summary>Gets where the cards are posted: the channel of Slack or the conversation of Teams.</summary>
	/// <value>Never blank.</value>
	public required string Destination { get; init; }

	/// <summary>Gets the demo user of each chat user who may decide.</summary>
	/// <value>The name of the demo user under the id of the chat user. Never empty.</value>
	public required IReadOnlyDictionary<string, string> Users { get; init; }
}

/// <summary>The demo's chat approval, the configuration section <c>Demo:Chat</c>. Off unless a chat service is set.</summary>
/// <remarks>
/// <para>
/// For Slack set <c>Demo:Chat:Slack:TeamId</c>, <c>Demo:Chat:Slack:Channel</c> and
/// <c>Demo:Chat:Slack:Users:{user id}</c>, whose value is the demo user. For Teams set
/// <c>Demo:Chat:Teams:TenantId</c>, <c>Demo:Chat:Teams:ConversationId</c> and
/// <c>Demo:Chat:Teams:Users:{Entra object id}</c>. Declare the connections <c>slack</c> and <c>teamsbot</c> under
/// <c>Connections</c>, or name others with the <c>Connection</c> key of each section.
/// </para>
/// <para>
/// The services call from the internet. Point a tunnel at <c>Demo:Chat:Url</c>, never at the API's or the screens'
/// address, which ask for no sign-in. Give the services <c>{tunnel}/v1/api/chat/slack</c> or
/// <c>{tunnel}/v1/api/chat/teams</c>. The demo answers the host names of <c>AllowedHosts</c> only: let the tunnel send
/// <c>localhost</c> as the host, or add its name there.
/// </para>
/// </remarks>
internal sealed record DemoChatOptions
{
	/// <summary>The key of the address that serves the chat callbacks.</summary>
	public const string URL_KEY = "Demo:Chat:Url";

	private const string DEFAULT_URL = "http://localhost:5282";

	/// <summary>Gets the settings of Slack.</summary>
	/// <value><see langword="null"/> when the section <c>Demo:Chat:Slack</c> is not there.</value>
	public DemoChatProviderOptions? Slack { get; private init; }

	/// <summary>Gets the settings of Microsoft Teams.</summary>
	/// <value><see langword="null"/> when the section <c>Demo:Chat:Teams</c> is not there.</value>
	public DemoChatProviderOptions? Teams { get; private init; }

	/// <summary>Gets the address that serves the chat callbacks and nothing else, which is what a tunnel is pointed at.</summary>
	/// <value>A plain loopback authority such as <c>http://localhost:5282</c>.</value>
	public required string Url { get; init; }

	/// <summary>Reads the settings.</summary>
	/// <param name="configuration">The configuration to read.</param>
	/// <returns>The settings, or <see langword="null"/> when no chat service is set.</returns>
	/// <exception cref="DemoStartupException">
	/// A chat service is set only in part, or the address is not a plain loopback address.
	/// </exception>
	public static DemoChatOptions? Read(IConfiguration configuration)
	{
		ArgumentNullException.ThrowIfNull(configuration);

		// A user of Slack is told apart by case; the GUID of a user of Teams is not.
		DemoChatProviderOptions? slack = ReadProvider(configuration, "Demo:Chat:Slack", "TeamId", "Channel", "slack", StringComparer.Ordinal);
		DemoChatProviderOptions? teams = ReadProvider(configuration, "Demo:Chat:Teams", "TenantId", "ConversationId", "teamsbot", StringComparer.OrdinalIgnoreCase);

		return slack is null && teams is null
			? null
			: new DemoChatOptions { Slack = slack, Teams = teams, Url = DemoOptions.ReadLoopbackUrl(configuration, URL_KEY, DEFAULT_URL) };
	}

	private static DemoChatProviderOptions? ReadProvider(
		IConfiguration configuration, string key, string tenantKey, string destinationKey, string connection, StringComparer users)
	{
		IConfigurationSection section = configuration.GetSection(key);
		if (!section.Exists())
		{
			return null;
		}

		Dictionary<string, string> table = new(users);
		foreach (IConfigurationSection user in section.GetSection("Users").GetChildren())
		{
			table[user.Key] = Required(section, $"Users:{user.Key}");
		}

		if (table.Count == 0)
		{
			throw new DemoStartupException($"{key}:Users must name at least one chat user: {key}:Users:<user id>=<demo user>.");
		}

		return new DemoChatProviderOptions
		{
			Connection = section["Connection"] is { Length: > 0 } configured ? configured : connection,
			TenantId = Required(section, tenantKey),
			Destination = Required(section, destinationKey),
			Users = table,
		};
	}

	private static string Required(IConfigurationSection section, string key)
		=> section[key] is { } value && !string.IsNullOrWhiteSpace(value)
			? value
			: throw new DemoStartupException($"{section.Path}:{key} must be set, or remove the section {section.Path}.");
}
