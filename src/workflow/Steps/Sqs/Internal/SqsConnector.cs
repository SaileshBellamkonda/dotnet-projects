// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>Binds a connection of type <c>sqs</c> and makes the client of its service.</summary>
/// <param name="secrets">Reads the settings.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class SqsConnector(IConnectionSecrets secrets)
{
	/// <summary>The connection type.</summary>
	public const string TYPE = "sqs";

	/// <summary>Gets what reads the settings.</summary>
	public IConnectionSecrets Secrets { get; } = secrets;

	/// <summary>Gets how a client is made for the settings of a connection.</summary>
	/// <value>Makes a client of the AWS SDK; a test replaces it.</value>
	public Func<SqsConnectionSettings, ISqsLink> Connect { get; init; } = static _ => throw new NotImplementedException();

	/// <summary>Reads the settings of a connection and makes a client, which the caller disposes.</summary>
	/// <param name="connection">The connection, which the caller has been allowed to use.</param>
	/// <param name="allowPlaintext">Whether the service may be reached without TLS.</param>
	/// <param name="secretForms">Receives the keys the client signs with, which no failure may hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the client.</returns>
	/// <exception cref="InvalidOperationException">A setting of the connection is missing or cannot be used.</exception>
	public Task<ISqsLink> OpenAsync(
		ConnectionDefinition connection, bool allowPlaintext, List<string> secretForms, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
