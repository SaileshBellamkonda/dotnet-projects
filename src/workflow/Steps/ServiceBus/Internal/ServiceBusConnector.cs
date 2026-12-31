// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Azure.Core;
using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>Binds a connection of type <c>servicebus</c> and opens its links, one of them shared per connection name.</summary>
/// <param name="secrets">Reads the settings.</param>
/// <param name="credentials">Gets the credential that the host registered under the name of a connection, or <see langword="null"/>.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class ServiceBusConnector(IConnectionSecrets secrets, Func<string, TokenCredential?> credentials) : IAsyncDisposable, IDisposable
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "servicebus";

	private readonly ConcurrentDictionary<string, Shared> _shared = new(StringComparer.Ordinal);

	/// <summary>Gets how a link is opened for the settings of a connection.</summary>
	/// <value>Opens a link over the Service Bus client; a test replaces it.</value>
	public Func<ServiceBusConnectionSettings, CancellationToken, Task<IServiceBusLink>> Connect { get; init; } = ServiceBusClientLink.OpenAsync;

	/// <summary>Reads the settings of a connection and opens a link of its own, which the caller disposes.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether a connection string may use no TLS.</param>
	/// <param name="secretForms">Receives the secrets that the service could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open link.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public async Task<IServiceBusLink> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		ServiceBusConnectionSettings settings = await ReadAsync(connection, allowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
		return await Connect(settings, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Gets the link that the sends of one connection share, and opens it when there is none that can be used.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether a connection string may use no TLS.</param>
	/// <param name="secretForms">Receives the secrets that the service could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the link, which the caller does not dispose.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	/// <remarks>
	/// The settings are read on every call. A link is replaced when it is closed or when they changed, so that a rotated key or a moved namespace
	/// takes effect. A link that still works is closed only with the connector, as sends may be on it.
	/// </remarks>
	public async Task<IServiceBusLink> GetSharedAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		ServiceBusConnectionSettings settings = await ReadAsync(connection, allowPlaintext, secretForms, cancellationToken).ConfigureAwait(false);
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
			foreach (IServiceBusLink replaced in shared.Replaced)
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
	private static async Task CloseAsync(IServiceBusLink? link)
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
	private async Task<ServiceBusConnectionSettings> ReadAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
	{
		if (!string.Equals(connection.Type, TYPE, StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' is not of the type '{TYPE}'.");
		}

		string? connectionString = await secrets.ReadAsync(connection, "ConnectionString", cancellationToken).ConfigureAwait(false);
		string? space = await secrets.ReadAsync(connection, "Namespace", cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrWhiteSpace(connectionString) == string.IsNullOrWhiteSpace(space))
		{
			throw new InvalidOperationException($"The connection '{connection.Name}' needs one of the settings 'ConnectionString' and 'Namespace'.");
		}

		if (string.IsNullOrWhiteSpace(connectionString))
		{
			if (Uri.CheckHostName(space) == UriHostNameType.Unknown)
			{
				throw new InvalidOperationException(
					$"The setting 'Namespace' of the connection '{connection.Name}' is a host name, such as 'name.servicebus.windows.net'.");
			}

			TokenCredential credential = credentials(connection.Name) ?? throw new InvalidOperationException(
				$"The connection '{connection.Name}' has a 'Namespace', so the host has to register a TokenCredential under its name.");
			return new ServiceBusConnectionSettings { Namespace = space, Credential = credential };
		}

		AddSecrets(connectionString, secretForms);
		try
		{
			_ = ServiceBusConnectionStringProperties.Parse(connectionString);
		}
		// What the client says about a connection string it cannot read can quote it
		catch (Exception exception) when (exception is FormatException or ArgumentException)
		{
			throw new InvalidOperationException($"The setting 'ConnectionString' of the connection '{connection.Name}' cannot be used.");
		}

		return allowPlaintext || !UsesPlaintext(connectionString)
			? new ServiceBusConnectionSettings { ConnectionString = connectionString }
			: throw new InvalidOperationException(
				$"The connection '{connection.Name}' asks for AMQP without TLS, which ServiceBusStepOptions.AllowPlaintext has to allow.");
	}

	// The client talks AMQP without TLS to the emulator, and only to what says it is one
	private static bool UsesPlaintext(string connectionString)
		=> Parts(connectionString).Any(static part => part.Name.Equals("UseDevelopmentEmulator", StringComparison.OrdinalIgnoreCase)
			&& bool.TryParse(part.Value, out bool emulator) && emulator);

	private static IEnumerable<(string Name, string Value)> Parts(string connectionString)
		=> connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(static part => part.Split('=', 2, StringSplitOptions.TrimEntries))
			.Where(static pair => pair.Length == 2 && pair[1].Length > 0)
			.Select(static pair => (pair[0], pair[1]));

	// The redactor knows referenced values as a whole; the keys inside a connection string are taken out here
	private static void AddSecrets(string connectionString, List<string> secretForms)
	{
		secretForms.Add(connectionString);
		foreach ((string name, string value) in Parts(connectionString))
		{
			if (name.Equals("SharedAccessKey", StringComparison.OrdinalIgnoreCase))
			{
				AddForms(value, secretForms);
			}
			else if (name.Equals("SharedAccessSignature", StringComparison.OrdinalIgnoreCase))
			{
				AddForms(value, secretForms);
				foreach (string parameter in value.Split('&', ' '))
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

	// The link of one connection name; the gate is held while it is opened or replaced
	private sealed class Shared
	{
		[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "The connector disposes it.")]
		public SemaphoreSlim Gate { get; } = new(1, 1);

		public IServiceBusLink? Link { get; set; }

		public List<IServiceBusLink> Replaced { get; } = [];

		public ServiceBusConnectionSettings? Settings { get; set; }
	}
}
