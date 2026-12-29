// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Writes the JSON web token with which a GitHub App signs in, signed with RS256.</summary>
/// <remarks>
/// The token is issued 60 seconds back, which GitHub recommends for clocks that differ, and expires 10 minutes after that, which is the longest
/// GitHub accepts.
/// </remarks>
internal static class GitHubAppJwt
{
	private static readonly TimeSpan s_backdated = TimeSpan.FromSeconds(60);

	private static readonly TimeSpan s_lifetime = TimeSpan.FromMinutes(10);

	/// <summary>Writes and signs a token.</summary>
	/// <param name="appId">The id or the client id of the app.</param>
	/// <param name="privateKey">The private key of the app as PEM.</param>
	/// <param name="now">The time the token is written.</param>
	/// <returns>The token.</returns>
	/// <exception cref="ArgumentException"><paramref name="privateKey"/> is not an unencrypted PEM key.</exception>
	/// <exception cref="CryptographicException">The key cannot be read or cannot sign, such as a public key.</exception>
	public static string Create(string appId, string privateKey, DateTimeOffset now)
	{
		using RSA key = RSA.Create();
		key.ImportFromPem(privateKey);

		DateTimeOffset issued = now - s_backdated;
		ArrayBufferWriter<byte> claims = new();
		using (Utf8JsonWriter writer = new(claims))
		{
			writer.WriteStartObject();
			writer.WriteNumber("iat", issued.ToUnixTimeSeconds());
			writer.WriteNumber("exp", (issued + s_lifetime).ToUnixTimeSeconds());
			writer.WriteString("iss", appId);
			writer.WriteEndObject();
		}

		string content = $"{Base64Url.EncodeToString("""{"alg":"RS256","typ":"JWT"}"""u8)}.{Base64Url.EncodeToString(claims.WrittenSpan)}";
		byte[] signature = key.SignData(Encoding.ASCII.GetBytes(content), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		return $"{content}.{Base64Url.EncodeToString(signature)}";
	}
}
