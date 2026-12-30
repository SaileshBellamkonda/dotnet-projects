// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Azure.Core;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>Binds a connection of type <c>servicebus</c> and opens its links, one of them shared per connection name.</summary>
/// <param name="secrets">Reads the settings.</param>
/// <param name="credentials">Gets the credential that the host registered under the name of a connection, or <see langword="null"/>.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class ServiceBusConnector(IConnectionSecrets secrets, Func<string, TokenCredential?> credentials)
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "servicebus";

	/// <summary>Gets what reads the settings.</summary>
	public IConnectionSecrets Secrets { get; } = secrets;

	/// <summary>Gets what finds the credential of a connection.</summary>
	public Func<string, TokenCredential?> Credentials { get; } = credentials;

	/// <summary>Gets how a link is opened for the settings of a connection.</summary>
	/// <value>Opens a link over the Service Bus client; a test replaces it.</value>
	public Func<ServiceBusConnectionSettings, CancellationToken, Task<IServiceBusLink>> Connect { get; init; }
		= static (_, _) => throw new NotImplementedException();

	/// <summary>Reads the settings of a connection and opens a link of its own, which the caller disposes.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="secretForms">Receives the secrets that the service could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open link.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public Task<IServiceBusLink> OpenAsync(ConnectionDefinition connection, List<string> secretForms, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <summary>Gets the link that the sends of one connection share, and opens it when there is none that can be used.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="secretForms">Receives the secrets that the service could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the link, which the caller does not dispose.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public Task<IServiceBusLink> GetSharedAsync(ConnectionDefinition connection, List<string> secretForms, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
