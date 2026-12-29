// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Text;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>A clock that a test moves forward. Timers and timestamps stay those of the system.</summary>
internal sealed class ShiftedClock : TimeProvider
{
	public TimeSpan Shift { get; set; }

	public override DateTimeOffset GetUtcNow() => System.GetUtcNow() + Shift;
}

/// <summary>
/// A GitHub App with a key made for the test run, and the answers of <c>POST /app/installations/{installation_id}/access_tokens</c> as the GitHub
/// REST API documentation shows them: status 201 with <c>token</c> and <c>expires_at</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class GitHubApp
{
	public const string APP_ID = "12345";

	public const string FIRST_TOKEN = "zq9installationone";

	public const string SECOND_TOKEN = "zq9installationtwo";

	private static readonly Lazy<RSA> s_key = new(static () => RSA.Create(2048));

	public static RSA Key => s_key.Value;

	/// <summary>The key as GitHub hands it out, in PKCS#1 form.</summary>
	public static string PrivateKey => Key.ExportRSAPrivateKeyPem();

	/// <summary>The answer that gives a token which lasts <paramref name="lifetime"/> from now.</summary>
	public static string Token(string token = FIRST_TOKEN, TimeSpan? lifetime = null)
		=> GitHubStepsServer.Reply("201 Created", string.Create(
			CultureInfo.InvariantCulture,
			$$$"""{"token":"{{{token}}}","expires_at":"{{{DateTimeOffset.UtcNow + (lifetime ?? TimeSpan.FromHours(1)):yyyy-MM-ddTHH:mm:ssZ}}}","permissions":{"issues":"write"}}"""));

	/// <summary>A host whose <c>github</c> connection signs in as the installation 42 of the app.</summary>
	public static GitHubConnectionHost Host(GitHubStepsServer server, TimeProvider? clock = null, params (string Key, string Value)[] settings)
		=> new(clock ?? TimeProvider.System, server.Address,
		[
			("Keys:app", PrivateKey),
			("Auth:Kind", "GitHubApp"),
			("Auth:AppId", APP_ID),
			("Auth:InstallationId", "42"),
			("Auth:PrivateKey", "secret:config:Keys:app"),
			.. settings,
		]);

	/// <summary>The token that a request signed in with, or <see langword="null"/> without one.</summary>
	public static string? Bearer(string request)
		=> request.Split("\r\n")
			.FirstOrDefault(static line => line.StartsWith("Authorization: Bearer ", StringComparison.OrdinalIgnoreCase))?["Authorization: Bearer ".Length..];

	/// <summary>Reads one part of a JSON web token.</summary>
	public static JsonElement Part(string token, int index)
		=> JsonElement.Parse(Encoding.UTF8.GetString(Base64Url.DecodeFromChars(token.Split('.')[index])));

	/// <summary>Whether the signature of a token is the RS256 signature of its first two parts by the key of the app.</summary>
	public static bool IsSigned(string token)
	{
		int end = token.LastIndexOf('.');
		return Key.VerifyData(
			Encoding.ASCII.GetBytes(token[..end]), Base64Url.DecodeFromChars(token.AsSpan(end + 1)), HashAlgorithmName.SHA256,
			RSASignaturePadding.Pkcs1);
	}
}
