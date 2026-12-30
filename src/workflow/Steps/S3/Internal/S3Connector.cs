// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Amazon;
using Amazon.Runtime;
using Amazon.S3;

namespace GoldBull.Workflow.Steps.S3.Internal;

/// <summary>Binds a connection of type <c>s3</c> and makes the client of its store.</summary>
/// <remarks>
/// A client is made for each call, so that a rotated key or a moved store takes effect at once. The HTTP connections are kept by the client
/// library.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class S3Connector
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "s3";

	// What the requests to a store with an address of its own are signed for when the connection names no region
	private const string DEFAULT_REGION = "us-east-1";

	// The longest one request may take, long enough for a file of the default limit on a slow line
	private static readonly TimeSpan _requestTimeout = TimeSpan.FromMinutes(30);

	/// <summary>Reads the settings of a connection and makes a client, which the caller disposes.</summary>
	/// <param name="secrets">Reads the settings.</param>
	/// <param name="connection">The connection.</param>
	/// <param name="allowPlaintext">Whether the store may be reached without TLS.</param>
	/// <param name="secretForms">Receives the keys the client signs with, which no failure may hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the client.</returns>
	/// <exception cref="InvalidOperationException">Thrown when a setting is missing or cannot be used. The message quotes no value.</exception>
	public static async Task<AmazonS3Client> OpenAsync(
		IConnectionSecrets secrets, ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms,
		CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		string accessKey = await RequireAsync(secrets, connection, "Auth:AccessKeyId", cancellationToken).ConfigureAwait(false);
		secretForms.Add(accessKey);
		string secretKey = await RequireAsync(secrets, connection, "Auth:SecretAccessKey", cancellationToken).ConfigureAwait(false);
		secretForms.Add(secretKey);

		string? serviceUrl = await secrets.ReadAsync(connection, "ServiceUrl", cancellationToken).ConfigureAwait(false);
		string? region = await secrets.ReadAsync(connection, "Region", cancellationToken).ConfigureAwait(false);

		AmazonS3Config config = new()
		{
			ForcePathStyle = Flag(connection, "ForcePathStyle"),
			Timeout = _requestTimeout,
		};
		if (Flag(connection, "ChecksumWhenRequired"))
		{
			config.RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED;
			config.ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED;
		}

		if (string.IsNullOrWhiteSpace(serviceUrl))
		{
			config.RegionEndpoint = string.IsNullOrWhiteSpace(region)
				? throw new InvalidOperationException($"The connection '{connection.Name}' needs a setting 'Region' or 'ServiceUrl'.")
				: RegionEndpoint.GetBySystemName(region);
		}
		else
		{
			config.ServiceURL = Address(connection, serviceUrl, allowPlaintext);
			config.AuthenticationRegion = string.IsNullOrWhiteSpace(region) ? DEFAULT_REGION : region;
		}

		return new AmazonS3Client(new BasicAWSCredentials(accessKey, secretKey), config);
	}

	private static string Address(ConnectionDefinition connection, string serviceUrl, bool allowPlaintext)
	{
		if (!Uri.TryCreate(serviceUrl, UriKind.Absolute, out Uri? address)
			|| (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp)
			|| address.UserInfo.Length > 0)
		{
			throw new InvalidOperationException(
				$"The setting 'ServiceUrl' of the connection '{connection.Name}' is not an http or https address without a user.");
		}

		// A store reads the first segment of a path as the bucket, or the path as the start of the key, and neither is what was allowed
		if (address.AbsolutePath != "/")
		{
			throw new InvalidOperationException($"The setting 'ServiceUrl' of the connection '{connection.Name}' has a path, which a store's address may not have.");
		}

		return address.Scheme == Uri.UriSchemeHttps || allowPlaintext
			? address.GetLeftPart(UriPartial.Authority)
			: throw new InvalidOperationException(
				$"The connection '{connection.Name}' asks for a store without TLS, which S3StepOptions.AllowPlaintext has to allow.");
	}

	private static bool Flag(ConnectionDefinition connection, string key)
	{
		string? setting = connection.GetOptional(key);
		if (setting is null)
		{
			return false;
		}

		return bool.TryParse(setting, out bool flag)
			? flag
			: throw new InvalidOperationException($"The setting '{key}' of the connection '{connection.Name}' is 'true' or 'false'.");
	}

	private static async Task<string> RequireAsync(
		IConnectionSecrets secrets, ConnectionDefinition connection, string key, CancellationToken cancellationToken)
	{
		string? value = await secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false);
		return string.IsNullOrWhiteSpace(value)
			? throw new InvalidOperationException($"The connection '{connection.Name}' has no setting '{key}'.")
			: value;
	}
}
