// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3.Internal;

/// <summary>The implementation of <see cref="IS3Steps"/> over a connection of type <c>s3</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="secrets">Reads the settings of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the store says.</param>
/// <param name="options">The allow lists and limits of this registration.</param>
/// <param name="logger">Receives the failures.</param>
internal sealed class S3Steps(
	IConnectionSource connections, IConnectionSecrets secrets, IConnectionRedactor redactor, S3StepOptions options,
	ILogger<S3Steps>? logger) : IS3Steps
{
	/// <summary>Gets the lookup of connections.</summary>
	public IConnectionSource Connections { get; } = connections;

	/// <summary>Gets what reads the settings.</summary>
	public IConnectionSecrets Secrets { get; } = secrets;

	/// <summary>Gets the redactor of connection secrets.</summary>
	public IConnectionRedactor Redactor { get; } = redactor;

	/// <summary>Gets the allow lists and limits.</summary>
	public S3StepOptions Options { get; } = options;

	/// <summary>Gets the logger of failures.</summary>
	public ILogger<S3Steps>? Logger { get; } = logger;

	/// <inheritdoc/>
	public Task<S3PutResultV1> PutV1Async(S3PutRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<S3GetResultV1> GetV1Async(S3GetRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<S3ListResultV1> ListV1Async(S3ListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<S3DeleteResultV1> DeleteV1Async(S3DeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<S3SignedLinkResultV1> SignedLinkV1Async(S3SignedLinkRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
