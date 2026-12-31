// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>Binds a connection of type <c>kafka</c> and opens its links, one of them shared per connection name.</summary>
/// <param name="secrets">Reads the settings.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class KafkaConnector(IConnectionSecrets secrets) : IAsyncDisposable, IDisposable
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "kafka";

	private readonly ConcurrentDictionary<string, Shared> _shared = new(StringComparer.Ordinal);

	/// <summary>Gets how a link is opened for the settings of a connection.</summary>
	/// <value>Opens a link over the Kafka client; a test replaces it.</value>
	public Func<KafkaConnectionSettings, CancellationToken, Task<IKafkaLink>> Connect { get; init; } = KafkaClientLink.OpenAsync;

	/// <summary>Gets how a consumer joins its group for the settings of a connection.</summary>
	/// <value>Subscribes with the Kafka client; a test replaces it.</value>
	public Func<KafkaConnectionSettings, KafkaSource, CancellationToken, Task<IKafkaSubscription>> Subscribe { get; init; }
		= KafkaClientSubscription.OpenAsync;

	/// <summary>Reads the settings of a connection and subscribes to a source.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether the connection may use a protocol without TLS.</param>
	/// <param name="source">The topic and group.</param>
	/// <param name="secretForms">Receives the secrets that the cluster or client could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the subscription, which the caller disposes.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public async Task<IKafkaSubscription> SubscribeAsync(
		ConnectionDefinition connection, bool allowPlaintext, KafkaSource source, List<string> secretForms, CancellationToken cancellationToken)
	{
		KafkaConnectionSettings settings = await ReadAsync(connection, allowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
		return await Subscribe(settings, source, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads the settings of a connection and opens a link of its own, which the caller disposes.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether the connection may use a protocol without TLS.</param>
	/// <param name="secretForms">Receives the secrets that the cluster or client could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open link.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public async Task<IKafkaLink> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		KafkaConnectionSettings settings = await ReadAsync(connection, allowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
		return await Connect(settings, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gets the link that the steps of one connection share, and opens it when there is none that can be used.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether the connection may use a protocol without TLS.</param>
	/// <param name="secretForms">Receives the secrets that the cluster or client could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the link, which the caller does not dispose.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	/// <remarks>
	/// The settings are read on every call. A link is replaced when its producer failed for good or when they changed, so that a rotated
	/// password or a moved cluster takes effect. A link that still works is closed only with the connector, as sends may be on it.
	/// </remarks>
	public async Task<IKafkaLink> GetSharedAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		KafkaConnectionSettings settings = await ReadAsync(connection, allowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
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
			foreach (IKafkaLink replaced in shared.Replaced)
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
	private static async Task CloseAsync(IKafkaLink? link)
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
	private async Task<KafkaConnectionSettings> ReadAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		InvalidOperationException Unusable(string setting, string expected)
			=> new($"The setting '{setting}' of the connection '{connection.Name}' {expected}.");

		async Task<string> Required(string setting)
		{
			string? value = await secrets.ReadAsync(connection, setting, cancellationToken).ConfigureAwait(false);
			return string.IsNullOrWhiteSpace(value) ? throw Unusable(setting, "is missing") : value;
		}

		string servers = await Required("BootstrapServers").ConfigureAwait(false);
		string? protocolName = await secrets.ReadAsync(connection, "SecurityProtocol", cancellationToken).ConfigureAwait(false);
		SecurityProtocol protocol = protocolName?.ToUpperInvariant() switch
		{
			null or "" or "SSL" => SecurityProtocol.Ssl,
			"SASLSSL" => SecurityProtocol.SaslSsl,
			"PLAINTEXT" => SecurityProtocol.Plaintext,
			"SASLPLAINTEXT" => SecurityProtocol.SaslPlaintext,
			_ => throw Unusable("SecurityProtocol", "is one of Ssl, SaslSsl, Plaintext and SaslPlaintext"),
		};
		if (!allowPlaintext && protocol is SecurityProtocol.Plaintext or SecurityProtocol.SaslPlaintext)
		{
			throw new InvalidOperationException(
				$"The connection '{connection.Name}' asks for Kafka without TLS, which KafkaStepOptions.AllowPlaintext has to allow.");
		}

		if (protocol is SecurityProtocol.Ssl or SecurityProtocol.Plaintext)
		{
			return new KafkaConnectionSettings { BootstrapServers = servers, SecurityProtocol = protocol };
		}

		SaslMechanism mechanism = (await Required("SaslMechanism").ConfigureAwait(false)).ToUpperInvariant() switch
		{
			"PLAIN" => SaslMechanism.Plain,
			"SCRAM-SHA-256" => SaslMechanism.ScramSha256,
			"SCRAM-SHA-512" => SaslMechanism.ScramSha512,
			_ => throw Unusable("SaslMechanism", "is one of PLAIN, SCRAM-SHA-256 and SCRAM-SHA-512"),
		};
		string user = await Required("User").ConfigureAwait(false);
		string password = await Required("Password").ConfigureAwait(false);
		secretForms.Add(password);
		return new KafkaConnectionSettings
		{
			BootstrapServers = servers,
			SecurityProtocol = protocol,
			SaslMechanism = mechanism,
			User = user,
			Password = password,
		};
	}

	// The link of one connection name; the gate is held while it is opened or replaced
	private sealed class Shared
	{
		[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The connector disposes it.")]
		public SemaphoreSlim Gate { get; } = new(1, 1);

		public IKafkaLink? Link { get; set; }

		public List<IKafkaLink> Replaced { get; } = [];

		public KafkaConnectionSettings? Settings { get; set; }
	}
}
