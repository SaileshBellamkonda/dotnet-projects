// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Tests the connections of one type.</summary>
public interface IConnectionTester
{
	/// <summary>Gets the connection type that the tester handles.</summary>
	string Type { get; }

	/// <summary>Tries the connection.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="cancellationToken">A token that cancels the test.</param>
	/// <returns>The outcome, which holds nothing that the service sent apart from the class of its status.</returns>
	ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken);
}
