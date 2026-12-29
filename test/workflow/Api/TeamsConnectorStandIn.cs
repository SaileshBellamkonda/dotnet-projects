// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Nodes;

using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Stands in for the Bot Connector as the issuer of its tokens: it serves the OpenID metadata document and the signing keys
/// from their public addresses, and signs tokens with a key of its own.
/// </summary>
/// <remarks>
/// The documents have the shape shown in Microsoft's "Authenticate requests with the Bot Connector API": the metadata names
/// the issuer <c>https://api.botframework.com</c> and the key document, and each key lists the channels it endorses in
/// <c>endorsements</c>.
/// </remarks>
internal sealed class TeamsConnectorStandIn : HttpMessageHandler
{
	public const string ISSUER = "https://api.botframework.com";
	public const string APP_ID = "0f1e2d3c-4b5a-4968-8778-695a4b3c2d1e";
	public const string SERVICE_URL = "https://smba.trafficmanager.net/teams/";

	private const string METADATA = "https://login.botframework.com/v1/.well-known/openidconfiguration";
	private const string KEYS = "https://login.botframework.com/v1/.well-known/keys";
	private const string KEY_ID = "connector-test-key";

	private readonly RSA _rsa = RSA.Create(2048);
	private int _requests;

	/// <summary>Gets or sets the channels the signing key endorses, or <see langword="null"/> to leave the member out.</summary>
	public IReadOnlyList<string>? Endorsements { get; set; } = ["skype", "msteams"];

	/// <summary>Gets the number of documents that were asked for.</summary>
	public int Requests => Volatile.Read(ref _requests);

	/// <summary>Signs a token as the Connector does, for the bot of the tests and the service address of the tests.</summary>
	/// <param name="issuer">The <c>iss</c> claim.</param>
	/// <param name="audience">The <c>aud</c> claim.</param>
	/// <param name="serviceUrl">The <c>serviceurl</c> claim, or <see langword="null"/> to leave it out.</param>
	/// <param name="expiresIn">How long from now the token ends; negative for one that has ended.</param>
	/// <param name="startsIn">How long from now the token begins to count.</param>
	/// <returns>The token.</returns>
	public string Token(
		string issuer = ISSUER,
		string audience = APP_ID,
		string? serviceUrl = SERVICE_URL,
		TimeSpan? expiresIn = null,
		TimeSpan? startsIn = null)
	{
		RsaSecurityKey key = new(_rsa) { KeyId = KEY_ID };
		return Sign(new SigningCredentials(key, SecurityAlgorithms.RsaSha256), issuer, audience, serviceUrl, expiresIn, startsIn);
	}

	/// <summary>Signs a token that claims the key id of the Connector with a key that is not its own.</summary>
	/// <returns>The token.</returns>
	public static string TokenOfAnotherKey()
	{
		using RSA other = RSA.Create(2048);
		RsaSecurityKey key = new(other) { KeyId = KEY_ID, CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false } };
		return Sign(new SigningCredentials(key, SecurityAlgorithms.RsaSha256), ISSUER, APP_ID, SERVICE_URL, null, null);
	}

	/// <summary>Signs a token with a shared secret made of the public key, which anybody can read.</summary>
	/// <returns>The token.</returns>
	public string TokenSignedWithThePublicKey()
	{
		SymmetricSecurityKey key = new(_rsa.ExportSubjectPublicKeyInfo()) { KeyId = KEY_ID };
		return Sign(new SigningCredentials(key, SecurityAlgorithms.HmacSha256), ISSUER, APP_ID, SERVICE_URL, null, null);
	}

	/// <summary>Writes a token nobody signed.</summary>
	/// <returns>The token.</returns>
	public static string UnsignedToken() => new JsonWebTokenHandler().CreateToken(Describe(ISSUER, APP_ID, SERVICE_URL, null, null));

	protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		_ = Interlocked.Increment(ref _requests);
		JsonObject? document = request.RequestUri?.AbsoluteUri switch
		{
			METADATA => new JsonObject
			{
				["issuer"] = ISSUER,
				["authorization_endpoint"] = "https://invalid.botframework.com",
				["jwks_uri"] = KEYS,
				["id_token_signing_alg_values_supported"] = new JsonArray("RS256"),
				["token_endpoint_auth_methods_supported"] = new JsonArray("private_key_jwt"),
			},
			KEYS => new JsonObject { ["keys"] = new JsonArray(Key()) },
			_ => null,
		};

		return Task.FromResult(document is null
			? new HttpResponseMessage(HttpStatusCode.NotFound)
			: new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(document.ToJsonString(), Encoding.UTF8, "application/json") });
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_rsa.Dispose();
		}

		base.Dispose(disposing);
	}

	private static string Sign(SigningCredentials credentials, string issuer, string audience, string? serviceUrl, TimeSpan? expiresIn, TimeSpan? startsIn)
	{
		SecurityTokenDescriptor descriptor = Describe(issuer, audience, serviceUrl, expiresIn, startsIn);
		descriptor.SigningCredentials = credentials;
		return new JsonWebTokenHandler().CreateToken(descriptor);
	}

	private static SecurityTokenDescriptor Describe(string issuer, string audience, string? serviceUrl, TimeSpan? expiresIn, TimeSpan? startsIn)
	{
		DateTime now = DateTime.UtcNow;
		SecurityTokenDescriptor descriptor = new()
		{
			Issuer = issuer,
			Audience = audience,
			IssuedAt = now.AddHours(-1),
			NotBefore = startsIn is { } start ? now + start : now.AddHours(-1),
			Expires = now + (expiresIn ?? TimeSpan.FromMinutes(30)),
		};
		if (serviceUrl is not null)
		{
			descriptor.Claims = new Dictionary<string, object> { ["serviceurl"] = serviceUrl };
		}

		return descriptor;
	}

	private JsonObject Key()
	{
		RSAParameters parameters = _rsa.ExportParameters(includePrivateParameters: false);
		JsonObject key = new()
		{
			["kty"] = "RSA",
			["use"] = "sig",
			["kid"] = KEY_ID,
			["n"] = Base64UrlEncoder.Encode(parameters.Modulus),
			["e"] = Base64UrlEncoder.Encode(parameters.Exponent),
		};

		// The published keys carry their certificate as well, from which the signing key may then be made.
		CertificateRequest request = new("CN=Bot Connector test", _rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
		key["x5t"] = Base64UrlEncoder.Encode(certificate.GetCertHash());
		key["x5c"] = new JsonArray(Convert.ToBase64String(certificate.RawData));
		if (Endorsements is not null)
		{
			key["endorsements"] = new JsonArray([.. Endorsements.Select(static channel => (JsonNode)JsonValue.Create(channel))]);
		}

		return key;
	}
}
