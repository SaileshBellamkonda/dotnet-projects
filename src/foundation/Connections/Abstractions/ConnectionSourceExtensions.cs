// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>The checked lookup of a connection for a step.</summary>
public static class ConnectionSourceExtensions
{
	/// <summary>Gets the definition of a connection that a step may use.</summary>
	/// <param name="source">The source of definitions.</param>
	/// <param name="name">The name of the connection.</param>
	/// <param name="stepName">The registered name of the step, a service key prefix included, or <see langword="null"/> when the caller has none.</param>
	/// <param name="cancellationToken">A token that cancels the lookup.</param>
	/// <returns>The definition.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ConnectionException">
	/// Thrown with <see cref="ConnectionFailureReason.UnknownConnection"/> when no connection has the name, and with
	/// <see cref="ConnectionFailureReason.StepNotAllowed"/> when <see cref="ConnectionDefinition.AllowsStep"/> refuses the step.
	/// </exception>
	public static async ValueTask<ConnectionDefinition> GetForStepAsync(this IConnectionSource source, string name, string? stepName, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(name);

		ConnectionDefinition? connection = await source.GetAsync(name, cancellationToken).ConfigureAwait(false);
		if (connection is null)
		{
			throw new ConnectionException(name, ConnectionFailureReason.UnknownConnection);
		}

		return connection.AllowsStep(stepName) ? connection : throw new ConnectionException(name, ConnectionFailureReason.StepNotAllowed);
	}
}
