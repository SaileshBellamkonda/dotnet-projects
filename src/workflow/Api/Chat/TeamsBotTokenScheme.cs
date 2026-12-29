// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Connections;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api.Chat;

/// <summary>The settings of the scheme that validates the token the Bot Connector sends for a Teams activity.</summary>
/// <param name="options">The chat approval settings, which name the connection of the bot.</param>
/// <remarks>
/// <para>
/// The rules are those of Microsoft's "Authenticate requests with the Bot Connector API": the issuer, the app id of the bot
/// as audience, the validity with five minutes of skew, and a signature with a key of the Bot Framework OpenID metadata
/// document. What the token says about the activity, its service address and the endorsement of its channel, is for the
/// callback to check, which reads the body.
/// </para>
/// <para>
/// The scheme answers on the Teams callback route only. A host without another scheme would otherwise have it as its default
/// and ask it about every request.
/// </para>
/// </remarks>
internal sealed partial class TeamsBotTokenScheme(WorkflowChatApprovalOptions options)
{
	/// <summary>The issuer of a token of the Bot Connector.</summary>
	public const string ISSUER = "https://api.botframework.com";

	/// <summary>The OpenID metadata document of the Bot Connector, which names its signing keys.</summary>
	public const string METADATA_ADDRESS = "https://login.botframework.com/v1/.well-known/openidconfiguration";

	/// <summary>The claim that holds the service address of the activity the token was issued for.</summary>
	public const string SERVICE_URL_CLAIM = "serviceurl";

	/// <summary>The channel id of Teams.</summary>
	public const string CHANNEL = "msteams";

	/// <summary>The key of the app id of the bot in its connection, where the steps read it from as well.</summary>
	private const string APP_ID_KEY = "Auth:ClientId";

	private const string ENDORSEMENTS = "endorsements";
	private const string ENDORSED_ITEM = "GoldBull.Workflow.Api.TeamsBot.Endorsed";

	// Read before a token is validated, because the audience is validated without waiting for anything
	private volatile string? _appId;

	/// <summary>Says whether the key that signed the token of a successful authentication endorses Teams.</summary>
	/// <param name="token">The result of authenticating with this scheme.</param>
	/// <returns><see langword="true"/> only when this scheme found the endorsement.</returns>
	public static bool EndorsesTeams(AuthenticateResult token)
		=> token.Properties?.Items.ContainsKey(ENDORSED_ITEM) == true;

	/// <summary>Says where the keys come from, which has to be known before the handler builds its key source.</summary>
	/// <param name="jwt">The options of the scheme.</param>
	public static void Configure(JwtBearerOptions jwt)
	{
		jwt.MetadataAddress = METADATA_ADDRESS;
		jwt.RequireHttpsMetadata = true;
	}

	/// <summary>Says what a token has to hold. Applied after every configuration, so that none meant for all schemes widens it.</summary>
	/// <param name="jwt">The options of the scheme.</param>
	public void Restrict(JwtBearerOptions jwt)
	{
		jwt.MapInboundClaims = false;
		jwt.EventsType = null;
		jwt.Events = new JwtBearerEvents
		{
			OnMessageReceived = ReadAppIdAsync,
			OnTokenValidated = ReadEndorsementAsync,
		};
		jwt.TokenValidationParameters = new TokenValidationParameters
		{
			ValidateIssuer = true,
			// Said outright: the handler would also take the issuer the metadata document names.
			IssuerValidator = static (issuer, _, _) => string.Equals(issuer, ISSUER, StringComparison.Ordinal)
				? issuer
				: throw new SecurityTokenInvalidIssuerException("The issuer is not the Bot Connector.") { InvalidIssuer = issuer },
			ValidateAudience = true,
			AudienceValidator = (audiences, _, _) => _appId is { Length: > 0 } appId && audiences.Contains(appId, StringComparer.Ordinal),
			ValidateLifetime = true,
			RequireExpirationTime = true,
			ClockSkew = TimeSpan.FromMinutes(5),
			RequireSignedTokens = true,
			ValidateIssuerSigningKey = true,
			// Only the key the token names, whose endorsements are then the ones that count.
			TryAllIssuerSigningKeys = false,
			ValidAlgorithms = [SecurityAlgorithms.RsaSha256, SecurityAlgorithms.RsaSha384, SecurityAlgorithms.RsaSha512],
		};
	}

	private async Task ReadAppIdAsync(MessageReceivedContext context)
	{
		if (context.HttpContext.GetEndpoint()?.Metadata.GetMetadata<TeamsChatEndpointMarker>() is null)
		{
			context.NoResult();
			return;
		}

		CancellationToken cancellationToken = context.HttpContext.RequestAborted;
		string name = options.Teams?.Connection ?? string.Empty;
		ConnectionDefinition? connection = await context.HttpContext.RequestServices.GetRequiredService<IConnectionSource>()
			.GetAsync(name, cancellationToken).ConfigureAwait(false);
		_appId = connection is null
			? null
			: await context.HttpContext.RequestServices.GetRequiredService<IConnectionSecrets>().ReadAsync(connection, APP_ID_KEY, cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrWhiteSpace(_appId))
		{
			LogNoAppId(context.HttpContext.RequestServices.GetRequiredService<ILogger<TeamsBotTokenScheme>>(), name);
		}
	}

	private static async Task ReadEndorsementAsync(TokenValidatedContext context)
	{
		string? keyId = (context.SecurityToken as JsonWebToken)?.SigningKey?.KeyId;
		OpenIdConnectConfiguration configuration = await context.Options.ConfigurationManager!
			.GetConfigurationAsync(context.HttpContext.RequestAborted).ConfigureAwait(false);
		JsonWebKey[] keys = keyId is null || configuration.JsonWebKeySet is null
			? []
			: [.. configuration.JsonWebKeySet.Keys.Where(key => string.Equals(key.Kid, keyId, StringComparison.Ordinal))];
		if (keys.Length > 0 && keys.All(Endorses))
		{
			context.Properties!.Items[ENDORSED_ITEM] = CHANNEL;
		}
	}

	// The list is a member the key has beyond the ones of the standard, read as JSON or as the objects made of it
	private static bool Endorses(JsonWebKey key)
		=> key.AdditionalData.TryGetValue(ENDORSEMENTS, out object? listed) && listed switch
		{
			JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray()
				.Any(static channel => channel.ValueKind == JsonValueKind.String && channel.ValueEquals(CHANNEL)),
			IEnumerable<object> channels => channels.OfType<string>().Contains(CHANNEL, StringComparer.Ordinal),
			_ => false,
		};

	[LoggerMessage(Level = LogLevel.Warning, Message = "Every Teams request is refused: connection '{Connection}' has no Auth:ClientId, the app id of the bot.")]
	private static partial void LogNoAppId(ILogger logger, string connection);
}
