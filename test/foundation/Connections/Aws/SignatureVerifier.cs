// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Connections.Aws;

/// <summary>
/// The service side of AWS Signature Version 4 for a request with its signature in the <c>Authorization</c> header, written from the description of the
/// signing process in the AWS documentation ("Create a signed AWS API request"): it rebuilds the canonical request from the bytes that arrived and
/// computes the signature from the secret. It serves services other than S3, which encode each path segment twice.
/// </summary>
internal static class SignatureVerifier
{
	public static bool Verifies(string request, string secret, string? sessionToken = null)
	{
		int end = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
		string[] head = request[..end].Split("\r\n");
		string body = request[(end + 4)..];
		string[] line = head[0].Split(' ');
		Dictionary<string, string> headers = head.Skip(1)
			.Select(static header => header.Split(':', 2))
			.ToDictionary(static parts => parts[0], static parts => parts[1].Trim(), StringComparer.OrdinalIgnoreCase);
		if (!headers.TryGetValue("Authorization", out string? authorization)
			|| !authorization.StartsWith("AWS4-HMAC-SHA256 ", StringComparison.Ordinal)
			|| (sessionToken is not null && headers.GetValueOrDefault("X-Amz-Security-Token") != sessionToken))
		{
			return false;
		}

		Dictionary<string, string> fields = authorization["AWS4-HMAC-SHA256 ".Length..].Split(',')
			.Select(static field => field.Trim().Split('=', 2))
			.ToDictionary(static parts => parts[0], static parts => parts[1]);
		string[] scope = fields["Credential"].Split('/');
		string[] signed = fields["SignedHeaders"].Split(';');
		if ((sessionToken is not null && !signed.Contains("x-amz-security-token")) || !signed.Contains("host") || !signed.Contains("x-amz-date"))
		{
			return false;
		}

		string hash = Hex(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
		if (headers["x-amz-content-sha256"] != hash)
		{
			return false;
		}

		string[] target = line[1].Split('?', 2);
		string path = string.Join('/', target[0].Split('/').Select(Uri.EscapeDataString));
		string query = string.Join('&', (target.Length > 1 ? target[1] : string.Empty)
			.Split('&', StringSplitOptions.RemoveEmptyEntries)
			.Select(static pair => pair.Split('=', 2))
			.Select(static pair => (Key: Encode(pair[0]), Value: Encode(pair.Length > 1 ? pair[1] : string.Empty)))
			.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
			.ThenBy(static pair => pair.Value, StringComparer.Ordinal)
			.Select(static pair => pair.Key + "=" + pair.Value));
		string canonical = string.Join('\n',
			line[0], path, query, string.Concat(signed.Select(name => name + ":" + headers[name] + "\n")), fields["SignedHeaders"], hash);
		string toSign = string.Join('\n',
			"AWS4-HMAC-SHA256", headers["x-amz-date"], string.Join('/', scope[1..]), Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))));
		byte[] key = Encoding.UTF8.GetBytes("AWS4" + secret);
		foreach (string part in scope[1..])
		{
			key = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(part));
		}

		return Hex(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(toSign))) == fields["Signature"];

		static string Encode(string value) => Uri.EscapeDataString(Uri.UnescapeDataString(value.Replace('+', ' ')));
	}

	private static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);
}
