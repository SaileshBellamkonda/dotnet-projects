// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3.Internal;

/// <summary>Tests an <c>s3</c> connection by signing a call to the store.</summary>
/// <param name="secrets">Reads the settings of a connection.</param>
/// <param name="options">Say whether a store may be reached without TLS.</param>
/// <param name="clock">Measures the time.</param>
/// <remarks>The result holds a reason and no text of the store.</remarks>
internal sealed class S3ConnectionTester(IConnectionSecrets secrets, IOptionsMonitor<S3StepOptions> options, TimeProvider clock) : IConnectionTester
{
	/// <inheritdoc/>
	public string Type => "s3";

	/// <summary>Gets what reads the settings.</summary>
	public IConnectionSecrets Secrets { get; } = secrets;

	/// <summary>Gets the options of the steps.</summary>
	public IOptionsMonitor<S3StepOptions> Options { get; } = options;

	/// <summary>Gets what measures the time.</summary>
	public TimeProvider Clock { get; } = clock;

	/// <inheritdoc/>
	public ValueTask<ConnectionTestResult> TestAsync(ConnectionDefinition connection, CancellationToken cancellationToken)
		=> throw new NotImplementedException();
}
