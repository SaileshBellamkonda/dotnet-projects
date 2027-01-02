// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>Binds a connection of type <c>rabbitmq</c> and opens its links, one of them shared per connection name.</summary>
/// <param name="secrets">Reads the settings that may be secret references: the server, the port, the virtual host, the user name and the password.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class RabbitMqConnector(IConnectionSecrets secrets) : IAsyncDisposable, IDisposable
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "rabbitmq";

	private const int TLS_PORT = 5671;
	private const int PLAIN_PORT = 5672;

	// How a setting that is read from a secret begins
	private const string SECRET_REFERENCE = "secret:";

	private readonly ConcurrentDictionary<string, Shared> _shared = new(StringComparer.Ordinal);

	/// <summary>Gets how a link is opened for the settings of a connection.</summary>
	/// <value>Opens a link over the RabbitMQ client; a test replaces it.</value>
	public Func<RabbitMqConnectionSettings, CancellationToken, Task<IRabbitMqLink>> Connect { get; init; } = RabbitMqClientLink.OpenAsync;

	/// <summary>Reads the settings of a connection and opens a link of its own, which the caller disposes.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether a connection may say that it uses no TLS.</param>
	/// <param name="secretForms">Receives the secrets that the broker could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open link.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public async Task<IRabbitMqLink> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		RabbitMqConnectionSettings settings = await ReadAsync(connection, allowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
		return await Connect(settings, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gets the link that the publishes of one connection share, and opens it when there is none that can be used.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether a connection may say that it uses no TLS.</param>
	/// <param name="secretForms">Receives the secrets that the broker could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the link, which the caller does not dispose.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	/// <remarks>
	/// The settings are read on every call. A link is replaced when it is closed or when they changed, so that a rotated secret or a moved broker
	/// takes effect. A link that still works is closed only with the connector, as publishes may be on it.
	/// </remarks>
	public async Task<IRabbitMqLink> GetSharedAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		RabbitMqConnectionSettings settings = await ReadAsync(connection, allowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
		Shared shared = _shared.GetOrAdd(connection.Name, static _ => new Shared());
		await shared.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (shared.Link is { IsOpen: true } && settings.SameAs(shared.Settings))
			{
				return shared.Link;
			}

			// A link that still works may have sends on it, so it stays open until the connector is disposed.
			if (shared.Link is { IsOpen: true } working)
			{
				shared.Replaced.Add(working);
			}
			else
			{
				await CloseAsync(shared.Link).ConfigureAwait(false);
			}

			shared.Link = null;
			shared.Link = await Connect(settings, cancellationToken).ConfigureAwait(false);
			shared.Settings = settings;
			return shared.Link;
		}
		finally
		{
			_ = shared.Gate.Release();
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (Shared shared in _shared.Values)
		{
			foreach (IRabbitMqLink replaced in shared.Replaced)
			{
				await CloseAsync(replaced).ConfigureAwait(false);
			}

			await CloseAsync(shared.Link).ConfigureAwait(false);
			shared.Gate.Dispose();
		}

		_shared.Clear();
	}

	/// <inheritdoc/>
	// A service provider that is disposed synchronously needs this, and there is nothing else to wait with.
	public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

	// No cancellation token: a link that is given up has to be closed also when the step was cancelled.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A link that is given up may fail to close.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "A link that is given up may fail to close.")]
	private static async Task CloseAsync(IRabbitMqLink? link)
	{
		if (link is null)
		{
			return;
		}

		try
		{
			await link.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// Nothing is left to do with it.
		}
	}

	// No message quotes a value, which can come from a secret
	private async Task<RabbitMqConnectionSettings> ReadAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		string host = await RequireAsync(connection, "Host", cancellationToken).ConfigureAwait(false);
		if (connection.GetRequired("Host").StartsWith(SECRET_REFERENCE, StringComparison.Ordinal))
		{
			secretForms.Add(host);
		}

		bool tls = Tls(connection);
		if (!tls && !allowPlaintext)
		{
			throw new InvalidOperationException(
				$"The connection '{connection.Name}' asks for AMQP without TLS, which RabbitMqStepOptions.AllowPlaintext has to allow.");
		}

		if (connection.GetOptional("Auth:Kind") is { } kind && !string.Equals(kind, "Basic", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' signs in to a RabbitMQ broker with the Auth:Kind 'Basic' only.");
		}

		string userName = await RequireAsync(connection, "Auth:UserName", cancellationToken).ConfigureAwait(false);
		string password = await RequireAsync(connection, "Auth:Password", cancellationToken).ConfigureAwait(false);
		if (!string.IsNullOrWhiteSpace(password))
		{
			secretForms.Add(password);
		}

		return new RabbitMqConnectionSettings
		{
			Host = host,
			Port = await PortAsync(connection, tls ? TLS_PORT : PLAIN_PORT, cancellationToken).ConfigureAwait(false),
			VirtualHost = await secrets.ReadAsync(connection, "VirtualHost", cancellationToken).ConfigureAwait(false) ?? "/",
			Tls = tls,
			UserName = userName,
			Password = password,
		};
	}

	private static bool Tls(ConnectionDefinition connection)
	{
		string? setting = connection.GetOptional("Tls");
		if (setting is null)
		{
			return true;
		}

		return bool.TryParse(setting, out bool tls)
			? tls
			: throw new InvalidOperationException($"The setting 'Tls' of the connection '{connection.Name}' is 'true' or 'false'.");
	}

	private async Task<int> PortAsync(ConnectionDefinition connection, int fallback, CancellationToken cancellationToken)
	{
		string? setting = await secrets.ReadAsync(connection, "Port", cancellationToken).ConfigureAwait(false);
		if (setting is null)
		{
			return fallback;
		}

		return int.TryParse(setting, NumberStyles.Integer, CultureInfo.InvariantCulture, out int port) && port is >= 1 and <= 65535
			? port
			: throw new InvalidOperationException($"The setting 'Port' of the connection '{connection.Name}' is not a port number.");
	}

	private async Task<string> RequireAsync(ConnectionDefinition connection, string key, CancellationToken cancellationToken)
		=> await secrets.ReadAsync(connection, key, cancellationToken).ConfigureAwait(false)
			?? throw new InvalidOperationException($"The connection '{connection.Name}' has no setting '{key}'.");

	// The link of one connection name; the gate is held while it is opened or replaced
	private sealed class Shared
	{
		[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The connector disposes it.")]
		public SemaphoreSlim Gate { get; } = new(1, 1);

		public IRabbitMqLink? Link { get; set; }

		public List<IRabbitMqLink> Replaced { get; } = [];

		public RabbitMqConnectionSettings? Settings { get; set; }
	}
}
