// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;

using Amazon.Runtime;
using Amazon.Runtime.Credentials;

namespace GoldBull.Connections.Aws.Internal;

/// <summary>
/// Signs every attempt of a request with AWS Signature Version 4: the method, the address, the body and the headers that AWS reads, which are
/// <c>Host</c>, <c>Content-Type</c>, <c>Content-MD5</c> and every <c>x-amz-</c> header.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class AwsSigV4ConnectionAuthenticator : IConnectionAuthenticator
{
	/// <summary>The kind, the value of <c>Auth:Kind</c>.</summary>
	public const string KIND = "AwsSigV4";

	private const string AMAZON_PREFIX = "x-amz-";

	// What the signer writes: a value of the caller would be kept in place of the computed one
	private static readonly string[] s_written = ["Authorization", "X-Amz-Date", "X-Amz-Content-Sha256", "X-Amz-Security-Token"];

	private readonly IConnectionSecrets _secrets;
	private readonly TimeProvider _clock;
	private readonly Func<AWSCredentials> _defaultCredentials;

	/// <summary>Initializes a new instance of the <see cref="AwsSigV4ConnectionAuthenticator"/> class.</summary>
	/// <param name="secrets">What the keys of the connections are read with.</param>
	/// <param name="clock">The time of the signatures, the system clock by default.</param>
	public AwsSigV4ConnectionAuthenticator(IConnectionSecrets secrets, TimeProvider? clock = null)
		: this(secrets, clock, static () => DefaultAWSCredentialsIdentityResolver.GetCredentials())
	{
	}

	/// <summary>Initializes a new instance of the <see cref="AwsSigV4ConnectionAuthenticator"/> class with default credentials of the caller.</summary>
	/// <param name="secrets">What the keys of the connections are read with.</param>
	/// <param name="clock">The time of the signatures, the system clock by default.</param>
	/// <param name="defaultCredentials">The default credential chain of the SDK.</param>
	internal AwsSigV4ConnectionAuthenticator(IConnectionSecrets secrets, TimeProvider? clock, Func<AWSCredentials> defaultCredentials)
	{
		ArgumentNullException.ThrowIfNull(secrets);
		ArgumentNullException.ThrowIfNull(defaultCredentials);

		_secrets = secrets;
		_clock = clock ?? TimeProvider.System;
		_defaultCredentials = defaultCredentials;
	}

	/// <inheritdoc />
	public string Kind => KIND;

	/// <inheritdoc />
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The text of the SDK can quote a key or a header value.")]
	public async ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(connection);

		string region = connection.GetRequired("Auth:Region");
		string service = connection.GetRequired("Auth:Service");
		Uri address = request.RequestUri is { IsAbsoluteUri: true } absolute ? absolute : throw Unavailable(connection);
		byte[]? body = request.Content is { } content ? await content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false) : null;
		AWSCredentials credentials = await CredentialsAsync(connection, cancellationToken).ConfigureAwait(false);

		foreach (string name in s_written)
		{
			_ = request.Headers.Remove(name);

			// A content takes a header of AWS too, but refuses to be asked for Authorization
			if (name.StartsWith(AMAZON_PREFIX, StringComparison.OrdinalIgnoreCase))
			{
				_ = request.Content?.Headers.Remove(name);
			}
		}

		Dictionary<string, string> covered = new(StringComparer.OrdinalIgnoreCase);
		Cover(covered, request.Headers);
		if (request.Content is not null)
		{
			Cover(covered, request.Content.Headers);
		}

		IReadOnlyDictionary<string, string> signed;
		try
		{
			signed = await AwsRequestSigner.SignAsync(request.Method, address, covered, body, credentials, region, service, _clock.GetUtcNow(), cancellationToken)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			throw Unavailable(connection);
		}

		foreach (KeyValuePair<string, string> header in signed)
		{
			_ = request.Headers.Remove(header.Key);
			_ = request.Headers.TryAddWithoutValidation(header.Key, header.Value);
		}
	}

	/// <inheritdoc />
	/// <remarks>After an answer 401 the request is signed once more, with the time of then and the keys read again.</remarks>
	public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(response);

		return new(response.StatusCode == HttpStatusCode.Unauthorized);
	}

	private static ConnectionException Unavailable(ConnectionDefinition connection) => new(connection.Name, ConnectionFailureReason.SecretUnavailable);

	private static void Cover(Dictionary<string, string> covered, HttpHeaders headers)
	{
		foreach (KeyValuePair<string, HeaderStringValues> header in headers.NonValidated)
		{
			if (header.Key.StartsWith(AMAZON_PREFIX, StringComparison.OrdinalIgnoreCase)
				|| header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase)
				|| header.Key.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)
				|| header.Key.Equals("Content-MD5", StringComparison.OrdinalIgnoreCase))
			{
				// Joined as .NET writes several values of one header
				covered[header.Key] = string.Join(", ", header.Value.Select(static value => value.Trim()));
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The text of the credential chain can quote what it read.")]
	private async ValueTask<AWSCredentials> CredentialsAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		bool fromChain = connection.GetBoolean("Auth:UseDefaultCredentials");
		string? accessKey = await _secrets.ReadAsync(connection, "Auth:AccessKeyId", cancellationToken).ConfigureAwait(false);
		string? secretKey = await _secrets.ReadAsync(connection, "Auth:SecretAccessKey", cancellationToken).ConfigureAwait(false);
		string? token = await _secrets.ReadAsync(connection, "Auth:SessionToken", cancellationToken).ConfigureAwait(false);
		if (fromChain)
		{
			// Keys beside the chain would leave open which identity signs
			if (accessKey is not null || secretKey is not null || token is not null)
			{
				throw new InvalidOperationException($"The connection '{connection.Name}' names keys and 'Auth:UseDefaultCredentials'.");
			}

			try
			{
				return _defaultCredentials();
			}
			catch (Exception)
			{
				throw Unavailable(connection);
			}
		}

		if (string.IsNullOrEmpty(accessKey) || string.IsNullOrEmpty(secretKey) || token is { Length: 0 })
		{
			throw Unavailable(connection);
		}

		return token is null ? new BasicAWSCredentials(accessKey, secretKey) : new SessionAWSCredentials(accessKey, secretKey, token);
	}
}
