// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>Binds a connection of type <c>rabbitmq</c> and opens its link.</summary>
/// <param name="secrets">Reads the secret references of a connection.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class RabbitMqConnector(IConnectionSecrets secrets)
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "rabbitmq";

	/// <summary>Gets the reader of the secret references.</summary>
	public IConnectionSecrets Secrets { get; } = secrets;

	/// <summary>Gets how a link is opened for the settings of a connection.</summary>
	/// <value>Opens a link over the RabbitMQ client; a test replaces it.</value>
	public Func<RabbitMqConnectionSettings, CancellationToken, Task<IRabbitMqLink>> Connect { get; init; }
		= static (_, _) => throw new NotImplementedException();

	/// <summary>Binds the settings of a connection and opens its link.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open link.</returns>
	public Task<IRabbitMqLink> OpenAsync(ConnectionDefinition connection, CancellationToken cancellationToken) => throw new NotImplementedException();
}
