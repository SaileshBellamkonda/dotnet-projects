// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;

using GoldBull.Connections.Authentication;
using GoldBull.Http;

namespace GoldBull.Connections.Pipeline;

/// <summary>Builds and keeps the client of each connection.</summary>
/// <param name="source">Gives the definitions and checks the step.</param>
/// <param name="secrets">Reads the base address and the proxy credentials.</param>
/// <param name="authenticators">The authenticators by kind.</param>
/// <param name="parsers">The rate limit parsers.</param>
/// <param name="clock">The time that limits, retries and rates go by.</param>
/// <remarks>
/// <para>
/// A client is built again when a setting, the base address or the proxy credentials of its connection are no longer the ones it was built with. The one
/// it replaces is not closed, since a step may still be using it, and is not kept alive either: it is collected with its connections once nobody holds
/// it. One that is still held when the provider is disposed is closed then.
/// </para>
/// </remarks>
internal sealed class ConnectionHttpClientProvider(
	IConnectionSource source,
	IConnectionSecrets secrets,
	ConnectionAuthenticators authenticators,
	IEnumerable<IRateLimitHintParser> parsers,
	TimeProvider clock)
	: IConnectionHttpClientProvider, IDisposable
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, (string Built, ConnectionClient Client)> _clients = new(StringComparer.OrdinalIgnoreCase);
	private readonly List<WeakReference<ConnectionClient>> _replaced = [];
	private bool _disposed;

	/// <inheritdoc />
	public async ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		ConnectionDefinition connection = await source.GetForStepAsync(connectionName, stepName, cancellationToken).ConfigureAwait(false);
		return await GetClientAsync(connection, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gets the client of a definition that the caller has looked up, without asking which step uses it.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="cancellationToken">A token that cancels the reading of its secrets.</param>
	/// <returns>The client.</returns>
	public async ValueTask<HttpClient> GetClientAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		string? address = await secrets.ReadAsync(connection, "BaseAddress", cancellationToken).ConfigureAwait(false);
		if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? baseAddress))
		{
			// The address can be a secret, so it is in no message
			throw new InvalidOperationException($"The setting 'BaseAddress' of the connection '{connection.Name}' is not an absolute address.");
		}

		OutboundAddressGuardOptions network = await ConnectionNetwork.ReadAsync(secrets, connection, cancellationToken).ConfigureAwait(false);
		string built = Fingerprint(connection, address, network.ProxyCredentials as NetworkCredential);

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			if (_clients.TryGetValue(connection.Name, out (string Built, ConnectionClient Client) kept))
			{
				if (kept.Built == built)
				{
					return kept.Client;
				}
			}

			ConnectionClient client = Build(connection, baseAddress, network);
			if (kept.Client is not null)
			{
				_ = _replaced.RemoveAll(static replaced => !replaced.TryGetTarget(out _));
				_replaced.Add(new WeakReference<ConnectionClient>(kept.Client));
			}

			_clients[connection.Name] = (built, client);
			return client;
		}
	}

	/// <inheritdoc />
	public void Dispose()
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			foreach ((_, ConnectionClient client) in _clients.Values)
			{
				client.Close();
			}

			foreach (WeakReference<ConnectionClient> replaced in _replaced)
			{
				if (replaced.TryGetTarget(out ConnectionClient? client))
				{
					client.Close();
				}
			}
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Each handler disposes its inner one, and the client disposes the outermost.")]
	private ConnectionClient Build(ConnectionDefinition connection, Uri baseAddress, OutboundAddressGuardOptions network)
	{
		// What can refuse the settings comes first, before there is a handler to dispose
		IConnectionAuthenticator? authenticator = authenticators.For(connection);
		int maxResponseBytes = ConnectionLimits.MaxResponseBytes(connection.Name, connection.GetOptional(ConnectionLimits.MAX_RESPONSE_BYTES));
		ConnectionResilience resilience = ConnectionResilience.Read(connection);
		RequestCheckHandler checks = new(connection, baseAddress);

		// An address that is a secret, or a key in the query, must be in no trace
		bool secretAddress = HiddenTelemetry.IsReference(connection, "BaseAddress");
		bool keyInQuery = string.Equals(connection.GetOptional("Auth:Kind"), "ApiKey", StringComparison.OrdinalIgnoreCase)
			&& !string.IsNullOrEmpty(connection.GetOptional("Auth:QueryParameter"));

		RateGate? rate = resilience.PermitsPerSecond is null ? null : new RateGate(connection.Name, resilience, clock);
		HttpMessageHandler chain = OutboundAddressGuard.CreateHandler(network);
		if (secretAddress || keyInQuery)
		{
			HiddenTelemetry.Apply(chain, secretAddress);
		}

		if (authenticator is not null)
		{
			chain = new AuthenticationHandler(connection, authenticator, rate) { InnerHandler = chain };
		}

		chain = new ResponseLimitHandler(connection.Name, maxResponseBytes) { InnerHandler = chain };
		chain = new RetryHandler(connection, resilience, parsers, clock, rate) { InnerHandler = chain };

		checks.InnerHandler = secretAddress ? new HiddenFailureHandler(connection.Name) { InnerHandler = chain } : chain;

		// The time limit of the connection, or of the request, is the one that applies
		return new ConnectionClient(checks) { BaseAddress = baseAddress, Timeout = System.Threading.Timeout.InfiniteTimeSpan };
	}

	// A hash, so that no second copy of a secret stays in memory
	private static string Fingerprint(ConnectionDefinition connection, string address, NetworkCredential? proxy)
	{
		IEnumerable<string?> parts = connection.Settings
			.OrderBy(static setting => setting.Key, StringComparer.OrdinalIgnoreCase)
			.SelectMany(static setting => new[] { setting.Key, setting.Value })
			.Prepend(connection.Type)
			.Append(address)
			.Append(proxy?.UserName)
			.Append(proxy?.Password);

		StringBuilder text = new();
		foreach (string? part in parts)
		{
			// Each part is preceded by its length, so that no two sets of parts read alike
			_ = text.Append(CultureInfo.InvariantCulture, $"{part?.Length ?? -1}:{part}");
		}

		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
	}
}
