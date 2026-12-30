// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob.Internal;

/// <summary>The implementation of <see cref="IAzureBlobSteps"/> over a connection of type <c>azure-storage</c>.</summary>
/// <param name="connections">Looks up the connection of a request.</param>
/// <param name="secrets">Reads the settings of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what the store says.</param>
/// <param name="options">The allow lists and limits of this registration.</param>
/// <param name="logger">Receives the failures.</param>
internal sealed class AzureBlobSteps(
	IConnectionSource connections, IConnectionSecrets secrets, IConnectionRedactor redactor, AzureBlobStepOptions options,
	ILogger<AzureBlobSteps>? logger) : IAzureBlobSteps
{
	/// <summary>Gets the lookup of connections.</summary>
	public IConnectionSource Connections { get; } = connections;

	/// <summary>Gets what reads the settings.</summary>
	public IConnectionSecrets Secrets { get; } = secrets;

	/// <summary>Gets the redactor of connection secrets.</summary>
	public IConnectionRedactor Redactor { get; } = redactor;

	/// <summary>Gets the allow lists and limits.</summary>
	public AzureBlobStepOptions Options { get; } = options;

	/// <summary>Gets the logger of failures.</summary>
	public ILogger<AzureBlobSteps>? Logger { get; } = logger;

	/// <inheritdoc/>
	public Task<AzureBlobPutResultV1> PutV1Async(AzureBlobPutRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<AzureBlobGetResultV1> GetV1Async(AzureBlobGetRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<AzureBlobListResultV1> ListV1Async(AzureBlobListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<AzureBlobDeleteResultV1> DeleteV1Async(AzureBlobDeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	public Task<AzureBlobSignedLinkResultV1> SignedLinkV1Async(AzureBlobSignedLinkRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
