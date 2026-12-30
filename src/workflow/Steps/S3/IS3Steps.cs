// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>Workflow steps that work with objects of Amazon S3 or an S3 compatible store, through a named connection.</summary>
/// <remarks>
/// <para>
/// Every request names a connection of type <c>s3</c>. Its settings are <c>ServiceUrl</c> (absent for Amazon S3), <c>Region</c>,
/// <c>ForcePathStyle</c> (<c>false</c>), <c>Auth:AccessKeyId</c>, <c>Auth:SecretAccessKey</c> and <c>ChecksumWhenRequired</c> (<c>false</c>;
/// <c>true</c> for a store that does not accept the checksums the client sends on its own). A <c>ServiceUrl</c> without TLS needs
/// <see cref="S3StepOptions.AllowPlaintext"/>. It names a host and a port
/// and has no path, because a store would read the path as part of the bucket or the key.
/// </para>
/// <para>
/// A connection that names no <c>AllowedSteps</c> can be used by the steps of this library only.
/// </para>
/// <para>
/// With a service key the step names are prefixed with it, for example <c>Partner/S3/Put</c>.
/// </para>
/// </remarks>
public interface IS3Steps
{
	/// <summary>Stores an object.</summary>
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
	/// <remarks>With <c>Overwrite</c> false an existing object is not replaced: the step succeeds only when it already holds the same content.</remarks>
	[Step(Name = "S3/Put", Version = "V1", Label = "Store an S3 object",
		Description = "Stores text, bytes or a file of the worker as an object of a bucket.", ConnectionsMarked = true)]
	Task<S3PutResultV1> PutV1Async(S3PutRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads an object.</summary>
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
	/// <remarks>Content in the result is limited to <see cref="S3StepOptions.MaxInlineBytes"/>, a file to <see cref="S3StepOptions.MaxFileBytes"/>.</remarks>
	[Step(Name = "S3/Get", Version = "V1", Label = "Read an S3 object",
		Description = "Reads an object into the result or into a file of the worker.", ConnectionsMarked = true)]
	Task<S3GetResultV1> GetV1Async(S3GetRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Lists objects of a bucket.</summary>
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
	/// <remarks>One call returns at most <see cref="S3StepOptions.MaxListEntries"/> entries and a token to go on with.</remarks>
	[Step(Name = "S3/List", Version = "V1", Label = "List S3 objects",
		Description = "Lists the objects of a bucket whose keys start with a prefix.", ConnectionsMarked = true)]
	Task<S3ListResultV1> ListV1Async(S3ListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Deletes an object.</summary>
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
	/// <remarks>Deleting an object that is not there succeeds, so a retried step does not fail.</remarks>
	[Step(Name = "S3/Delete", Version = "V1", Label = "Delete an S3 object",
		Description = "Deletes an object of a bucket.", ConnectionsMarked = true)]
	Task<S3DeleteResultV1> DeleteV1Async(S3DeleteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Signs a link to an object.</summary>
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
	[Step(Name = "S3/SignedLink", Version = "V1", Label = "Sign an S3 link",
		Description = "Signs a short lived link that reads, or where allowed writes, one object.", ConnectionsMarked = true)]
	Task<S3SignedLinkResultV1> SignedLinkV1Async(S3SignedLinkRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
