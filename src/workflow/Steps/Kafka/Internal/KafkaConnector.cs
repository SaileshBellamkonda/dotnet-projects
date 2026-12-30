// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>Binds a connection of type <c>kafka</c> and opens its links, one of them shared per connection name.</summary>
/// <param name="secrets">Reads the settings.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class KafkaConnector(IConnectionSecrets secrets)
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "kafka";

	/// <summary>Gets what reads the settings.</summary>
	public IConnectionSecrets Secrets { get; } = secrets;

	/// <summary>Gets how a link is opened for the settings of a connection.</summary>
	/// <value>Opens a link over the Kafka client; a test replaces it.</value>
	public Func<KafkaConnectionSettings, CancellationToken, Task<IKafkaLink>> Connect { get; init; }
		= static (_, _) => throw new NotImplementedException();

	/// <summary>Reads the settings of a connection and opens a link of its own, which the caller disposes.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether the connection may use a protocol without TLS.</param>
	/// <param name="secretForms">Receives the secrets that the cluster or client could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open link.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public Task<IKafkaLink> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
		=> throw new NotImplementedException();

	/// <summary>Gets the link that the steps of one connection share, and opens it when there is none that can be used.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether the connection may use a protocol without TLS.</param>
	/// <param name="secretForms">Receives the secrets that the cluster or client could repeat, also when the call fails.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the link, which the caller does not dispose.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public Task<IKafkaLink> GetSharedAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
