// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Core;
using Azure.Storage;
using Azure.Storage.Blobs;

namespace GoldBull.Workflow.Steps.AzureBlob.Internal;

/// <summary>The client of an account and what signs its links.</summary>
/// <param name="Client">The client.</param>
/// <param name="Key">The account key of the connection string, or <see langword="null"/> when the connection names none.</param>
/// <param name="UsesCredential">Whether the client signs in with the credential the host registered.</param>
internal sealed record AzureBlobAccount(BlobServiceClient Client, StorageSharedKeyCredential? Key, bool UsesCredential);

/// <summary>Binds a connection of type <c>azure-storage</c> and makes the client of its account.</summary>
/// <param name="secrets">Reads the settings.</param>
/// <param name="credentials">Gets the credential that the host registered under the name of a connection, or <see langword="null"/>.</param>
/// <remarks>
/// A client is made for each call, so that a rotated key or a moved account takes effect at once. The HTTP connections are kept by the client
/// library.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class AzureBlobConnector(IConnectionSecrets secrets, Func<string, TokenCredential?> credentials)
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "azure-storage";

	/// <summary>Reads the settings of a connection and makes a client, which sends nothing yet.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="allowPlaintext">Whether the account may be reached without TLS.</param>
	/// <param name="secretForms">Receives the connection string and the keys in it, which no failure may hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the account.</returns>
	/// <exception cref="InvalidOperationException">Thrown when a setting is missing or cannot be used. The message quotes no value.</exception>
	public async Task<AzureBlobAccount> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		string? connectionString = await secrets.ReadAsync(connection, "ConnectionString", cancellationToken).ConfigureAwait(false);
		string? accountUrl = await secrets.ReadAsync(connection, "AccountUrl", cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrWhiteSpace(connectionString) == string.IsNullOrWhiteSpace(accountUrl))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' needs one of the settings 'ConnectionString' and 'AccountUrl'.");
		}

		BlobServiceClient client = string.IsNullOrWhiteSpace(connectionString)
			? WithCredential(connection, accountUrl!)
			: WithConnectionString(connection, connectionString, secretForms);

		// The client library reads an account from the path only where the host is an IP address, and as one segment. Any other path takes the
		// place of the container, or drops it, and a blob would be written somewhere else than the allow list was asked about
		string path = client.Uri.AbsolutePath;
		bool pathFits = client.Uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6
			? path.Split('/') is ["", { Length: > 0 }] or ["", { Length: > 0 }, ""]
			: path == "/";
		if (!pathFits)
		{
			throw new InvalidOperationException(
				$"The connection '{connection.Name}' cannot use the path of the address: with an IP address as host it names the account and nothing else, and with a host name there is none.");
		}

		bool usesCredential = string.IsNullOrWhiteSpace(connectionString);
		return client.Uri.Scheme == Uri.UriSchemeHttps || (client.Uri.Scheme == Uri.UriSchemeHttp && allowPlaintext)
			? new AzureBlobAccount(client, usesCredential ? null : SharedKey(connectionString!), usesCredential)
			: throw new InvalidOperationException(
				$"The connection '{connection.Name}' asks for an account without TLS, which AzureBlobStepOptions.AllowPlaintext has to allow.");
	}

	private static BlobServiceClient WithConnectionString(ConnectionDefinition connection, string connectionString, List<string> secretForms)
	{
		AddSecrets(connectionString, secretForms);
		try
		{
			return new BlobServiceClient(connectionString);
		}
		// What the client says about a connection string it cannot read can quote it
		catch (Exception exception) when (exception is FormatException or ArgumentException or InvalidOperationException)
		{
			throw new InvalidOperationException($"The setting 'ConnectionString' of the connection '{connection.Name}' cannot be used.");
		}
	}

	private BlobServiceClient WithCredential(ConnectionDefinition connection, string accountUrl)
	{
		// A token is sent with every request, so there is no plaintext here whatever the options say
		if (!Uri.TryCreate(accountUrl, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps
			|| address.UserInfo.Length > 0 || address.Query.Length > 0)
		{
			throw new InvalidOperationException(
				$"The setting 'AccountUrl' of the connection '{connection.Name}' is not an https address without a user and a query.");
		}

		TokenCredential credential = credentials(connection.Name) ?? throw new InvalidOperationException(
			$"The connection '{connection.Name}' has an 'AccountUrl', so the host has to register a TokenCredential under its name.");
		return new BlobServiceClient(address, credential);
	}

	// The account key that signs links; the client keeps its own to itself
	private static StorageSharedKeyCredential? SharedKey(string connectionString)
	{
		Dictionary<string, string> parts = Parts(connectionString)
			.GroupBy(static part => part.Name, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(static group => group.Key, static group => group.Last().Value, StringComparer.OrdinalIgnoreCase);
		return parts.TryGetValue("AccountName", out string? name) && parts.TryGetValue("AccountKey", out string? key)
			? new StorageSharedKeyCredential(name, key)
			: null;
	}

	private static IEnumerable<(string Name, string Value)> Parts(string connectionString)
		=> connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(static part => part.Split('=', 2))
			.Where(static pair => pair.Length == 2 && pair[1].Length > 0)
			.Select(static pair => (pair[0], pair[1]));

	// The redactor knows referenced values as a whole; the keys inside a connection string are taken out here
	private static void AddSecrets(string connectionString, List<string> secretForms)
	{
		secretForms.Add(connectionString);
		foreach ((string name, string value) in Parts(connectionString))
		{
			if (name.Equals("AccountKey", StringComparison.OrdinalIgnoreCase))
			{
				AddForms(value, secretForms);
			}
			else if (name.Equals("SharedAccessSignature", StringComparison.OrdinalIgnoreCase))
			{
				AddForms(value.TrimStart('?'), secretForms);
				foreach (string parameter in value.TrimStart('?').Split('&'))
				{
					if (parameter.StartsWith("sig=", StringComparison.OrdinalIgnoreCase) && parameter.Length > 4)
					{
						AddForms(parameter[4..], secretForms);
					}
				}
			}
		}
	}

	private static void AddForms(string value, List<string> secretForms)
	{
		secretForms.Add(value);
		secretForms.Add(Uri.EscapeDataString(value));
		secretForms.Add(Uri.UnescapeDataString(value));
	}
}
