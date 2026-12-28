// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>Tests an <c>ftp</c> connection by signing in, the way the Ftp steps do.</summary>
/// <param name="connector">Opens the signed-in session.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>The result holds a reason and no text of the server.</remarks>
internal sealed class FtpConnectionTester(FtpConnector connector, TimeProvider clock) : IConnectionTester
{
	/// <summary>Gets what opens the session.</summary>
	internal FtpConnector Connector { get; } = connector;

	/// <summary>Gets what measures the time.</summary>
	internal TimeProvider Clock { get; } = clock;

	/// <inheritdoc/>
	public string Type => FtpConnector.TYPE;

	/// <inheritdoc/>
	public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
