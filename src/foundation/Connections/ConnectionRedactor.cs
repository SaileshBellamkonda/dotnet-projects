// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text;

using GoldBull.Connections.Authentication;
using GoldBull.Connections.Pipeline;

namespace GoldBull.Connections;

/// <summary>Collects the secrets of a connection for a redaction.</summary>
/// <param name="secrets">Resolves the values of the settings.</param>
/// <param name="tokens">Knows the access tokens that it handed out.</param>
internal sealed class ConnectionRedactor(IConnectionSecrets secrets, ConnectionAccessTokenProvider tokens) : IConnectionRedactor
{
	// A part of an address, or a value of an authenticator of the host, that is shorter is taken for a word
	private const int SHORTEST_PART = 8;

	private const string AUTHORIZATION = "Authorization";

	// The settings of the built-in kinds that are secrets however they are written
	private static readonly string[] _secretKeys =
		["Auth:Key", "Auth:Password", "Auth:Token", "Auth:ClientSecret", "Auth:RefreshToken", "Network:ProxyPassword"];

	/// <inheritdoc />
	public async ValueTask<IConnectionRedaction> CreateAsync(ConnectionDefinition connection, HttpRequestMessage? sentRequest, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);

		HashSet<string> found = new(StringComparer.Ordinal);

		// A secret that cannot be read fails the redaction: without it the text would go on with it
		foreach ((string key, string _) in connection.Settings.Where(setting => HiddenTelemetry.IsReference(connection, setting.Key)))
		{
			Add(found, await secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false));
		}

		foreach (string key in _secretKeys)
		{
			foreach (string value in await BothAsync(connection, key, cancellationToken).ConfigureAwait(false))
			{
				Add(found, value);
			}
		}

		if (string.Equals(connection.GetOptional("Auth:Kind"), "Basic", StringComparison.OrdinalIgnoreCase))
		{
			await AddBasicAsync(found, connection, "Auth:UserName", "Auth:Password", cancellationToken).ConfigureAwait(false);
		}

		await AddBasicAsync(found, connection, "Network:ProxyUserName", "Network:ProxyPassword", cancellationToken).ConfigureAwait(false);

		foreach (string token in tokens.HandedOut(connection.Name))
		{
			Add(found, token);
		}

		if (HiddenTelemetry.IsReference(connection, "BaseAddress"))
		{
			AddAddress(found, await secrets.ReadAsync(connection, "BaseAddress", cancellationToken).ConfigureAwait(false));
		}

		if (sentRequest is not null)
		{
			AddSent(found, connection, sentRequest);
		}

		return new ConnectionRedaction([.. found]);
	}

	// The value and its percent encoded forms, as a URI and as a form write them, with hex digits of either case
	private static void Add(HashSet<string> found, string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return;
		}

		foreach (string form in (string[])[value, Uri.EscapeDataString(value), WebUtility.UrlEncode(value)])
		{
			_ = found.Add(form);
			_ = found.Add(LowerHex(form));
		}
	}

	private static string LowerHex(string encoded)
	{
		char[] characters = encoded.ToCharArray();
		for (int index = 0; index + 2 < characters.Length; index++)
		{
			if (characters[index] == '%' && char.IsAsciiHexDigit(characters[index + 1]) && char.IsAsciiHexDigit(characters[index + 2]))
			{
				characters[index + 1] = char.ToLowerInvariant(characters[index + 1]);
				characters[index + 2] = char.ToLowerInvariant(characters[index + 2]);
				index += 2;
			}
		}

		return new string(characters);
	}

	private static void AddAddress(HashSet<string> found, string? address)
	{
		Add(found, address);
		if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? parsed))
		{
			return;
		}

		Add(found, parsed.AbsoluteUri);
		Add(found, parsed.GetLeftPart(UriPartial.Path));

		// A path of one slash is in nearly every text
		string path = parsed.AbsolutePath;
		if (path.Trim('/').Length > 0)
		{
			foreach (string form in (string[])[path, path.TrimEnd('/')])
			{
				Add(found, form);
				Add(found, Uri.UnescapeDataString(form));
			}
		}

		foreach (string segment in path.Split('/'))
		{
			if (segment.Length >= SHORTEST_PART)
			{
				Add(found, segment);
				Add(found, Uri.UnescapeDataString(segment));
			}
		}

		foreach ((string _, string raw, string value) in Query(parsed))
		{
			Add(found, raw);
			Add(found, value);
		}
	}

	// The parameters of the query, each with its value as written and decoded
	private static IEnumerable<(string Name, string Raw, string Value)> Query(Uri address) =>
		address.Query.TrimStart('?')
			.Split('&', StringSplitOptions.RemoveEmptyEntries)
			.Select(static parameter => parameter.Split('=', 2))
			.Select(static parts =>
			{
				string raw = parts.Length > 1 ? parts[1] : string.Empty;
				return (Uri.UnescapeDataString(parts[0]), raw, Uri.UnescapeDataString(raw));
			});

	// What the request carries, and what the authenticator added to it for an attempt and took off again
	private static void AddSent(HashSet<string> found, ConnectionDefinition connection, HttpRequestMessage sent)
	{
		AddHeader(found, sent.Headers, AUTHORIZATION);

		if (string.Equals(connection.GetOptional("Auth:Kind"), "ApiKey", StringComparison.OrdinalIgnoreCase))
		{
			if (connection.GetOptional("Auth:Header") is { Length: > 0 } header)
			{
				AddHeader(found, sent.Headers, header);
			}

			if (connection.GetOptional("Auth:QueryParameter") is { Length: > 0 } parameter && sent.RequestUri is { IsAbsoluteUri: true } address)
			{
				foreach ((string name, string raw, string value) in Query(address))
				{
					if (string.Equals(name, parameter, StringComparison.Ordinal))
					{
						Add(found, raw);
						Add(found, value);
					}
				}
			}
		}

		if (sent.Options.TryGetValue(AuthenticationHandler.Added, out List<KeyValuePair<string, string>>? added))
		{
			foreach ((string name, string value) in added)
			{
				if (name.Equals(AUTHORIZATION, StringComparison.OrdinalIgnoreCase))
				{
					AddCredential(found, value);
				}
				else if (value.Length >= SHORTEST_PART)
				{
					Add(found, value);
				}
			}
		}
	}

	private static void AddHeader(HashSet<string> found, HttpHeaders headers, string name)
	{
		if (headers.NonValidated.TryGetValues(name, out HeaderStringValues values))
		{
			foreach (string value in values)
			{
				AddCredential(found, value);
			}
		}
	}

	// The whole value and, after a scheme, the credential alone
	private static void AddCredential(HashSet<string> found, string value)
	{
		Add(found, value);
		int space = value.IndexOf(' ', StringComparison.Ordinal);
		if (space >= 0)
		{
			Add(found, value[(space + 1)..]);
		}
	}

	// The current value of a setting and the previous one, whichever are there
	private async ValueTask<List<string>> BothAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
	{
		List<string> values = [];
		foreach (string name in (string[])[key, key.Insert(key.LastIndexOf(':') + 1, "Previous")])
		{
			if (await secrets.ReadAsync(connection, name, cancellationToken).ConfigureAwait(false) is { } value)
			{
				values.Add(value);
			}
		}

		return values;
	}

	private async ValueTask AddBasicAsync(
		HashSet<string> found, ConnectionDefinition connection, string userKey, string passwordKey, CancellationToken cancellationToken)
	{
		List<string> users = await BothAsync(connection, userKey, cancellationToken).ConfigureAwait(false);
		List<string> passwords = await BothAsync(connection, passwordKey, cancellationToken).ConfigureAwait(false);
		if (users.Count == 0 && passwords.Count == 0)
		{
			return;
		}

		foreach (string user in users.DefaultIfEmpty(string.Empty))
		{
			foreach (string password in passwords.DefaultIfEmpty(string.Empty))
			{
				Add(found, Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}")));
			}
		}
	}

	// Its ToString is that of object, which names the type only
	private sealed class ConnectionRedaction(string[] secretsToFind) : IConnectionRedaction
	{
		private const string REDACTED = "[redacted]";

		public string Redact(string text)
		{
			ArgumentNullException.ThrowIfNull(text);

			// Every place of every secret first: taking one out at a time would leave the end of one that overlaps another
			List<(int Start, int End)> places = [];
			foreach (string secret in secretsToFind)
			{
				for (int at = text.IndexOf(secret, StringComparison.Ordinal); at >= 0; at = text.IndexOf(secret, at + 1, StringComparison.Ordinal))
				{
					places.Add((at, at + secret.Length));
				}
			}

			if (places.Count == 0)
			{
				return text;
			}

			places.Sort();
			StringBuilder redacted = new();
			int copied = 0;
			(int start, int end) = places[0];
			foreach ((int nextStart, int nextEnd) in places.Skip(1))
			{
				if (nextStart < end)
				{
					end = Math.Max(end, nextEnd);
					continue;
				}

				_ = redacted.Append(text, copied, start - copied).Append(REDACTED);
				copied = end;
				(start, end) = (nextStart, nextEnd);
			}

			return redacted.Append(text, copied, start - copied).Append(REDACTED).Append(text, end, text.Length - end).ToString();
		}
	}
}
