// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Authentication;

/// <summary>Sends the API key of <c>Auth:Key</c> in the header named by <c>Auth:Header</c> or the query parameter named by <c>Auth:QueryParameter</c>.</summary>
/// <param name="secrets">Resolves the key.</param>
internal sealed class ApiKeyAuthenticator(IConnectionSecrets secrets) : IConnectionAuthenticator
{
	private const string HEADER = "Auth:Header";

	private const string PARAMETER = "Auth:QueryParameter";

	/// <inheritdoc />
	public string Kind => "ApiKey";

	/// <inheritdoc />
	public async ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(connection);

		string? header = connection.GetOptional(HEADER);
		string? parameter = connection.GetOptional(PARAMETER);
		if (string.IsNullOrEmpty(header) == string.IsNullOrEmpty(parameter))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' needs one of the settings '{HEADER}' and '{PARAMETER}'.");
		}

		if (!string.IsNullOrEmpty(header) && !IsRequestHeader(header))
		{
			throw new InvalidOperationException($"The setting '{HEADER}' of the connection '{connection.Name}' is no name of a request header.");
		}

		string key = await Credential.RequireAsync(secrets, connection, "Auth:Key", cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrEmpty(header))
		{
			Uri address = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
			request.RequestUri = WithParameter(address, parameter!, key);
		}
		else
		{
			_ = request.Headers.Remove(header);
			_ = request.Headers.TryAddWithoutValidation(header, key);
		}
	}

	/// <inheritdoc />
	public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken) =>
		ValueTask.FromResult(false);

	// Asked of a message of its own: for a name that is not one of a request header, removing it from a request throws
	private static bool IsRequestHeader(string name)
	{
		using HttpRequestMessage probe = new();
		return probe.Headers.TryAddWithoutValidation(name, string.Empty);
	}

	// Each attempt is authenticated, so a parameter of the name that is already there is replaced
	private static Uri WithParameter(Uri address, string name, string value)
	{
		IEnumerable<string> kept = address.Query.TrimStart('?')
			.Split('&', StringSplitOptions.RemoveEmptyEntries)
			.Where(part => !string.Equals(Uri.UnescapeDataString(part.Split('=', 2)[0].Replace('+', ' ')), name, StringComparison.Ordinal));
		string query = string.Join('&', [.. kept, $"{Uri.EscapeDataString(name)}={Uri.EscapeDataString(value)}"]);
		return new Uri($"{address.GetLeftPart(UriPartial.Path)}?{query}");
	}
}
