// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Http.Internal;

/// <summary>Builds the request of <c>Http/Send</c> from its input, and refuses what may not be sent.</summary>
/// <remarks>No message of this class quotes a value of the input, which can carry a secret and is kept in the history.</remarks>
internal static class HttpRequestFactory
{
	// The common names of credential headers, and what the connection or the client sets. A name of its own that a service uses is not known here.
	private static readonly HashSet<string> FORBIDDEN_HEADERS = new(StringComparer.OrdinalIgnoreCase)
	{
		"Authorization", "Proxy-Authorization", "Authentication", "Cookie", "Cookie2", "X-Api-Key", "Api-Key", "ApiKey", "X-Api-Token", "X-Auth-Token",
		"X-Access-Token", "Private-Token", "X-Gitlab-Token", "X-Vault-Token", "X-Amz-Security-Token", "X-Goog-Api-Key", "Ocp-Apim-Subscription-Key",
		"Host", "Transfer-Encoding", "Connection", "Proxy-Connection",
		"Keep-Alive", "Upgrade", "TE", "Trailer", "Expect",
	};

	// The characters of a header name, as RFC 9110 section 5.6.2 lists them.
	private static readonly SearchValues<char> TOKEN_CHARACTERS =
		SearchValues.Create("!#$%&'*+-.^_`|~0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

	/// <summary>Refuses a time or size limit that is not positive and a key with a control character.</summary>
	/// <param name="request">The input of the step.</param>
	/// <exception cref="ArgumentException">A limit or the key cannot be used.</exception>
	public static void CheckLimits(HttpSendRequestV1 request)
	{
		if (request.Timeout <= TimeSpan.Zero || request.MaxResponseBytes <= 0)
		{
			throw new ArgumentException("Timeout and MaxResponseBytes must be greater than zero.", nameof(request));
		}

		if (request.IdempotencyKey is { } key && (string.IsNullOrWhiteSpace(key) || key.Any(char.IsControl)))
		{
			throw new ArgumentException("IdempotencyKey must not be blank or hold a control character.", nameof(request));
		}
	}

	/// <summary>Reads the method of a request.</summary>
	/// <param name="method">The method as written.</param>
	/// <returns>The method.</returns>
	/// <exception cref="ArgumentException">The text is not a method.</exception>
	public static HttpMethod ReadMethod(string method)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(method);
		try
		{
			return HttpMethod.Parse(method);
		}
		catch (FormatException)
		{
			throw new ArgumentException("The method is not an HTTP method.", nameof(method));
		}
	}

	/// <summary>Joins the path of a request with its query parameters, escaped.</summary>
	/// <param name="request">The input of the step.</param>
	/// <returns>The path as <see cref="ConnectionRequestUri"/> takes it.</returns>
	public static string PathAndQuery(HttpSendRequestV1 request)
	{
		ArgumentNullException.ThrowIfNull(request.Path);
		if (request.Query is not { Count: > 0 } query)
		{
			return request.Path;
		}

		string added = string.Join('&', query.Select(static pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));
		return request.Path + (request.Path.Contains('?', StringComparison.Ordinal) ? "&" : "?") + added;
	}

	/// <summary>Builds the message of a request, with its headers, its body and the options of the connection.</summary>
	/// <param name="method">The method.</param>
	/// <param name="address">The address, built by <see cref="ConnectionRequestUri"/>.</param>
	/// <param name="request">The input of the step.</param>
	/// <param name="options">The options of the step, whose allowed roots bound the file parts.</param>
	/// <returns>The message, which owns the body.</returns>
	/// <exception cref="ArgumentException">A header or the body cannot be used.</exception>
	/// <exception cref="ConfinedPathException">A file part is outside the allowed roots.</exception>
	public static HttpRequestMessage Create(HttpMethod method, Uri address, HttpSendRequestV1 request, HttpStepOptions options)
	{
		HttpRequestMessage message = new(method, address);
		try
		{
			foreach ((string name, string value) in request.Headers ?? new Dictionary<string, string>())
			{
				AddHeader(message.Headers, name, value);
			}

			message.Content = request.Body is null ? null : Content(request.Body, options);
			message.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.Default);
			if (request.IdempotencyKey is { } key)
			{
				message.Options.Set(ConnectionRequestOptions.IdempotencyKey, key);
			}

			if (request.Timeout is { } timeout)
			{
				message.Options.Set(ConnectionRequestOptions.Timeout, timeout);
			}

			if (request.MaxResponseBytes is { } bytes)
			{
				message.Options.Set(ConnectionRequestOptions.MaxResponseBytes, bytes);
			}

			return message;
		}
		catch
		{
			message.Dispose();
			throw;
		}
	}

	private static void AddHeader(HttpRequestHeaders headers, string name, string value)
	{
		if (name.Length == 0 || name.AsSpan().ContainsAnyExcept(TOKEN_CHARACTERS))
		{
			throw new ArgumentException("A header name is not valid.", nameof(name));
		}

		// Some servers read an underscore as a dash.
		string dashed = name.Replace('_', '-');
		if (FORBIDDEN_HEADERS.Contains(dashed) || dashed.StartsWith("Content-", StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("A header that carries a credential, or that the connection or the body sets, cannot be given.", nameof(name));
		}

		if (value is null || value.Any(static character => char.IsControl(character) && character != '\t') || !headers.TryAddWithoutValidation(name, value))
		{
			throw new ArgumentException("A header value is not valid.", nameof(value));
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The message disposes its content.")]
	private static HttpContent Content(HttpBodyV1 body, HttpStepOptions options)
	{
		int forms = (body.Text is null ? 0 : 1) + (body.Json is null ? 0 : 1) + (body.Form is null ? 0 : 1) + (body.Parts is null ? 0 : 1);
		if (forms != 1)
		{
			throw new ArgumentException("A body holds exactly one of Text, Json, Form and Parts.", nameof(body));
		}

		if (body.Text is not null)
		{
			return Text(body.Text, body.ContentType ?? "text/plain; charset=utf-8");
		}

		if (body.Json is not null)
		{
			return Text(body.Json.ToJsonString(), body.ContentType ?? "application/json");
		}

		if (body.ContentType is not null)
		{
			throw new ArgumentException("A form or a multipart body has a content type of its own.", nameof(body));
		}

		return body.Form is not null ? new FormUrlEncodedContent(body.Form) : Multipart(body.Parts!, options);
	}

	private static ByteArrayContent Text(string text, string contentType)
	{
		MediaTypeHeaderValue type = ContentType(contentType);
		ByteArrayContent content = new(Encoding.UTF8.GetBytes(text));
		content.Headers.ContentType = type;
		return content;
	}

	private static MediaTypeHeaderValue ContentType(string contentType)
		=> MediaTypeHeaderValue.TryParse(contentType, out MediaTypeHeaderValue? parsed)
			? parsed
			: throw new ArgumentException("A content type is not valid.", nameof(contentType));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The multipart content disposes its parts.")]
	private static MultipartFormDataContent Multipart(IReadOnlyList<HttpPartV1> parts, HttpStepOptions options)
	{
		if (parts.Count == 0)
		{
			throw new ArgumentException("A multipart body needs at least one part.", nameof(parts));
		}

		MultipartFormDataContent multipart = [];
		try
		{
			foreach (HttpPartV1 part in parts)
			{
				// Read first: a part can hold an open file, which nothing closes until the multipart content has it.
				MediaTypeHeaderValue? type = part.ContentType is null ? null : ContentType(part.ContentType);
				(HttpContent content, string? fileName) = Part(part, options);
				try
				{
					if (type is not null)
					{
						content.Headers.ContentType = type;
					}

					if (fileName is null)
					{
						multipart.Add(content, part.Name);
					}
					else
					{
						// The name of a file on disk was not checked, and can be one the content refuses.
						multipart.Add(content, part.Name, fileName);
					}
				}
				catch
				{
					content.Dispose();
					throw;
				}
			}

			return multipart;
		}
		catch
		{
			multipart.Dispose();
			throw;
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The multipart content disposes its parts, and a part content its stream.")]
	private static (HttpContent Content, string? FileName) Part(HttpPartV1 part, HttpStepOptions options)
	{
		string? given = part.FileName;
		if (!IsFieldText(part.Name) || (given is not null && !IsFieldText(given)))
		{
			throw new ArgumentException("A part name or file name is blank or holds a quote or a control character.", nameof(part));
		}

		if ((part.Value is null ? 0 : 1) + (part.ContentBase64 is null ? 0 : 1) + (part.LocalPath is null ? 0 : 1) != 1)
		{
			throw new ArgumentException("A part holds exactly one of Value, ContentBase64 and LocalPath.", nameof(part));
		}

		if (part.Value is not null)
		{
			return (new StringContent(part.Value), given);
		}

		if (part.ContentBase64 is not null)
		{
			try
			{
				return (new ByteArrayContent(Convert.FromBase64String(part.ContentBase64)), given);
			}
			catch (FormatException)
			{
				throw new ArgumentException("ContentBase64 is not Base64.", nameof(part));
			}
		}

		ConfinedPathResolver resolver = new(options.AllowedRoots.Where(static root => !string.IsNullOrWhiteSpace(root)));
		string path = resolver.Resolve(part.LocalPath!, ConfinedPathIntent.Read);
		return (new StreamContent(File.OpenRead(path)), given ?? Path.GetFileName(path));
	}

	private static bool IsFieldText(string? text) => !string.IsNullOrWhiteSpace(text) && !text.Any(static character => character == '"' || char.IsControl(character));
}
