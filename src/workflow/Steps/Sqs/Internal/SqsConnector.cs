// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>Binds a connection of type <c>sqs</c> and makes the client of its service.</summary>
/// <param name="secrets">Reads the settings.</param>
/// <remarks>A client is made for each call, so that a rotated key or a moved service takes effect at once.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class SqsConnector(IConnectionSecrets secrets)
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "sqs";

	// What the requests to a service with an address of its own are signed for when the connection names no region
	private const string DEFAULT_REGION = "us-east-1";

	/// <summary>Gets how a client is made for the settings of a connection.</summary>
	/// <value>Makes a client of the AWS SDK; a test replaces it.</value>
	public Func<SqsConnectionSettings, ISqsLink> Connect { get; init; } = static settings => new SqsClientLink(settings);

	/// <summary>Reads the settings of a connection and makes a client, which the caller disposes.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether the service may be reached without TLS.</param>
	/// <param name="secretForms">Receives the keys the client signs with, which no failure may hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the client.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used. The message quotes no value.</exception>
	public async Task<ISqsLink> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		async Task<string?> Optional(string setting)
		{
			string? value = await secrets.ReadAsync(connection, setting, cancellationToken).ConfigureAwait(false);
			return string.IsNullOrWhiteSpace(value) ? null : value;
		}

		string? accessKey = await Optional("Auth:AccessKeyId").ConfigureAwait(false);
		if (accessKey is not null)
		{
			secretForms.Add(accessKey);
		}

		string? secretKey = await Optional("Auth:SecretAccessKey").ConfigureAwait(false);
		if (secretKey is not null)
		{
			secretForms.Add(secretKey);
		}

		if ((accessKey is null) != (secretKey is null))
		{
			string missing = accessKey is null ? "Auth:AccessKeyId" : "Auth:SecretAccessKey";
			throw new InvalidOperationException(
				$"The connection '{connection.Name}' has no setting '{missing}'. Set both keys, or neither to use the default credentials.");
		}

		string? region = await Optional("Region").ConfigureAwait(false);
		string? serviceUrl = await Optional("ServiceUrl").ConfigureAwait(false);
		if (region is null && serviceUrl is null)
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' needs a setting 'Region' or 'ServiceUrl'.");
		}

		return Connect(new SqsConnectionSettings
		{
			Region = serviceUrl is null ? region : region ?? DEFAULT_REGION,
			ServiceUrl = serviceUrl is null ? null : Address(connection, serviceUrl, allowPlaintext),
			AccessKeyId = accessKey,
			SecretAccessKey = secretKey,
		});
	}

	private static string Address(ConnectionDefinition connection, string serviceUrl, bool allowPlaintext)
	{
		if (!Uri.TryCreate(serviceUrl, UriKind.Absolute, out Uri? address)
			|| (address.Scheme != Uri.UriSchemeHttps && address.Scheme != Uri.UriSchemeHttp)
			|| address.UserInfo.Length > 0 || address.Query.Length > 0 || address.Fragment.Length > 0)
		{
			throw new InvalidOperationException(
				$"The setting 'ServiceUrl' of the connection '{connection.Name}' is not an http or https address without a user, query or fragment.");
		}

		// A path would be read as part of the address of a queue, which is not what was allowed
		if (address.AbsolutePath != "/")
		{
			throw new InvalidOperationException($"The setting 'ServiceUrl' of the connection '{connection.Name}' has a path, which a service's address may not have.");
		}

		return address.Scheme == Uri.UriSchemeHttps || allowPlaintext
			? address.GetLeftPart(UriPartial.Authority)
			: throw new InvalidOperationException(
				$"The connection '{connection.Name}' asks for a service without TLS, which SqsStepOptions.AllowPlaintext has to allow.");
	}
}
