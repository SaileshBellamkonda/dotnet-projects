// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// What a RESTCONF call asks for. It never holds a credential; those belong to the <see cref="DeviceTarget"/> or to the credential provider.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 sections 3 and 4, RFC 8072 section 2 and RFC 8527 section 3.1.</para>
/// </remarks>
public sealed record RestConfRequest
{
	/// <summary>Gets the path of the data resource below the data resource of the root, or the operation to invoke.</summary>
	/// <value>
	/// For example <c>ietf-interfaces:interfaces</c>; empty (the default) is the datastore itself. For <see cref="IRestConfClient.InvokeOperationAsync(DeviceTarget, RestConfRequest, CancellationToken)"/> it is <c>module:operation</c>.
	/// </value>
	/// <remarks>The text has the form of RFC 8040 section 3.5.3 and is already percent-encoded: a reserved character in a key value is written as its escape, for example <c>interface=ge-0%2F0</c>.
	/// The key values of a list whose name is in <c>PayloadRedaction:RedactedNames</c> are replaced by a mask in the intent that policies, write gates and the audit read, in the plan of a dry run, in the transcript and in the texts of the device that a failure keeps.
	/// A rule on the path can therefore match such a list, and never its key values. The same values are also hidden by their value, as they are written decoded and escaped, in the bodies of a dry run, in the recorded
	/// bodies and in the texts of the device that a failure keeps. A value of fewer than three characters is not hidden by its value, and a device that writes a value in another form than these two brings it back. The request that is sent is not changed.</remarks>
	public string Path { get; init; } = string.Empty;

	/// <summary>Gets the encoding of the exchange.</summary>
	/// <value><see langword="null"/> (the default) for the <c>encoding</c> setting that the platform of the device states in its endpoint hints, else <see cref="RestConfOptions.PreferredEncoding"/>.</value>
	public RestConfEncoding? Encoding { get; init; }

	/// <summary>Gets the query parameters.</summary>
	/// <value><see langword="null"/> for none.</value>
	public RestConfQuery? Query { get; init; }

	/// <summary>Gets the datastore of a device that has several.</summary>
	/// <value>The identity, for example <c>ietf-datastores:operational</c>; <see langword="null"/> for the data resource of the root.</value>
	public string? Datastore { get; init; }

	/// <summary>Gets the entity tag the resource must still have.</summary>
	/// <value>The <c>If-Match</c> precondition.</value>
	public string? IfMatch { get; init; }

	/// <summary>Gets the time after which the resource must not have changed.</summary>
	/// <value>The <c>If-Unmodified-Since</c> precondition.</value>
	public DateTimeOffset? IfUnmodifiedSince { get; init; }

	/// <summary>Gets the data that is sent: the resource of a write, or the input of an operation.</summary>
	/// <value><see langword="null"/> for a request without a body.</value>
	public RestConfPayload? Body { get; init; }

	/// <summary>Gets the edits of <see cref="IRestConfClient.PatchEditsAsync(DeviceTarget, RestConfRequest, CancellationToken)"/>, in the order they are applied.</summary>
	/// <value>Empty for every other call.</value>
	public IReadOnlyList<RestConfEdit> Edits { get; init; } = [];

	/// <summary>Gets the identifier of a YANG Patch.</summary>
	/// <value>The <c>patch-id</c>; <see langword="null"/> to let the client choose one.</value>
	public string? PatchId { get; init; }

	/// <summary>Gets the comment of a YANG Patch.</summary>
	/// <value>The <c>comment</c>.</value>
	public string? Comment { get; init; }

	/// <summary>Gets a value indicating whether the call is only planned.</summary>
	/// <value><see langword="true"/> sends nothing and returns the plan in <see cref="RestConfResponse.PlannedText"/>.</value>
	public bool DryRun { get; init; }

	/// <summary>Gets what the caller declares that an operation of <see cref="IRestConfClient.InvokeOperationAsync(DeviceTarget, RestConfRequest, CancellationToken)"/> does to the device.</summary>
	/// <value>
	/// <see cref="DeviceOperationAccess.Read"/> declares the operation read-only, which counts only when <see cref="RestConfOptions.ReadOnlyOperations"/> names it. <see langword="null"/> (the default) and every other value mean a write.
	/// The other calls ignore it.
	/// </value>
	public DeviceOperationAccess? AccessHint { get; init; }
}
