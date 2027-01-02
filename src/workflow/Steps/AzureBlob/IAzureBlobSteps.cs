// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>Workflow steps that work with blobs of Azure Blob Storage, through a named connection.</summary>
/// <remarks>
/// <para>
/// Every request names a connection of type <c>azure-storage</c>. It has either <c>ConnectionString</c>, or <c>AccountUrl</c> with a
/// <c>TokenCredential</c> that the host registers as a keyed service under the name of the connection. An account that is reached with
/// <c>http</c> needs <see cref="AzureBlobStepOptions.AllowPlaintext"/>. An address that names the account in its path, as that of an emulator
/// does, has to have an IP address as its host and
/// the account as its only segment. An address with a host name has no path.
/// </para>
/// <para>
/// A connection that names no <c>AllowedSteps</c> can be used by the steps of this library only.
/// </para>
/// <para>
/// With a service key the step names are prefixed with it, for example <c>Partner/AzureBlob/Put</c>.
/// </para>
/// </remarks>
public interface IAzureBlobSteps
{
	/// <summary>Stores a blob.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the step.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or outside the allow lists and limits (before any connection), the connection cannot be used, or the store refuses
	/// the call.
	/// </exception>
	/// <remarks>With <c>Overwrite</c> false an existing blob is not replaced: the step succeeds only when it already holds the same content.</remarks>
	[Step(Name = "AzureBlob/Put", Version = "V1", Label = "Store a blob",
		Description = "Stores text, bytes or a file of the worker as a blob of a container.", ConnectionsMarked = true)]
	Task<AzureBlobPutResultV1> PutV1Async(AzureBlobPutRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a blob.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the step.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or outside the allow lists and limits (before any connection), the connection cannot be used, or the store refuses
	/// the call.
	/// </exception>
	/// <remarks>Content in the result is limited to <see cref="AzureBlobStepOptions.MaxInlineBytes"/>, a file to <see cref="AzureBlobStepOptions.MaxFileBytes"/>.</remarks>
	[Step(Name = "AzureBlob/Get", Version = "V1", Label = "Read a blob",
		Description = "Reads a blob into the result or into a file of the worker.", ConnectionsMarked = true)]
	Task<AzureBlobGetResultV1> GetV1Async(AzureBlobGetRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Lists blobs of a container.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the step.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or outside the allow lists and limits (before any connection), the connection cannot be used, or the store refuses
	/// the call.
	/// </exception>
	/// <remarks>One call returns at most <see cref="AzureBlobStepOptions.MaxListEntries"/> entries and a token to go on with.</remarks>
	[Step(Name = "AzureBlob/List", Version = "V1", Label = "List blobs",
		Description = "Lists the blobs of a container whose keys start with a prefix.", ConnectionsMarked = true)]
	Task<AzureBlobListResultV1> ListV1Async(AzureBlobListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Deletes a blob.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the step.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or outside the allow lists and limits (before any connection), the connection cannot be used, or the store refuses
	/// the call.
	/// </exception>
	/// <remarks>Deleting a blob that is not there succeeds, so a retried step does not fail.</remarks>
	[Step(Name = "AzureBlob/Delete", Version = "V1", Label = "Delete a blob",
		Description = "Deletes a blob of a container.", ConnectionsMarked = true)]
	Task<AzureBlobDeleteResultV1> DeleteV1Async(AzureBlobDeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Signs a link to a blob.</summary>
	/// <param name="request">The request.</param>
	/// <param name="context">
	/// The context of the run, which the engine supplies; a workflow leaves it out. Its step name is what the connection is asked to admit.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the step.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">
	/// The request is incomplete or outside the allow lists and limits (before any connection), the connection cannot be used, or the store refuses
	/// the call.
	/// </exception>
	/// <remarks>The link is a secret. It is not logged, and the workflow history keeps it as it is.</remarks>
	[Step(Name = "AzureBlob/SignedLink", Version = "V1", Label = "Sign a blob link",
		Description = "Signs a short lived link that reads, or where allowed writes, one blob.", ConnectionsMarked = true)]
	Task<AzureBlobSignedLinkResultV1> SignedLinkV1Async(AzureBlobSignedLinkRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
