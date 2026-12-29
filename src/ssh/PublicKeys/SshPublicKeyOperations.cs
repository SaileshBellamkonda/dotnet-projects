// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Audit;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// Carries out one request of the subsystem on the keys and certificates of one user, after the gates, the access policy
/// and the audit record. An instance answers one request.
/// </summary>
/// <remarks>
/// <para>
/// On a server with operating system accounts this runs in the monitor, with the user of its own login record, and the
/// request comes from the network process.
/// </para>
/// <para>
/// Specification: RFC 4819 sections 3 to 5; RFC 7076 sections 3 to 6.
/// </para>
/// </remarks>
internal sealed partial class SshPublicKeyOperations(
	string userName,
	SshPublicKeySubsystemOptions options,
	ISshAuthorizedKeyStore keys,
	ISshRegistry registry,
	SshPublicKeyGates gates,
	ILogger? logger,
	ISshAuditRecorder? audit)
{
	private const int MAXIMUM_NAMESPACE_LENGTH = 300;

	private int _version;

	/// <summary>Carries out a request.</summary>
	/// <returns>The status and, for a request that lists, what it lists.</returns>
	public async ValueTask<SshPublicKeyAnswer> AnswerAsync(SshPublicKeyCall call, CancellationToken cancellationToken)
	{
		_version = call.Version;
		_change = ChangeOf(call.Name);
		List<System.Buffers.ArrayBufferWriter<byte>> entries = [];
		SshPublicKeyStatus status = call.Request is { } request
			? await DispatchAsync(request, entries, cancellationToken).ConfigureAwait(false)
			: SshPublicKeyStatus.GeneralFailure;
		await RecordRefusalAsync(status, cancellationToken).ConfigureAwait(false);

		return new SshPublicKeyAnswer(status, entries);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A store that fails fails the request, not the subsystem.")]
	private async Task<SshPublicKeyStatus> DispatchAsync(
		SshPublicKeyRequest request,
		List<System.Buffers.ArrayBufferWriter<byte>> answer,
		CancellationToken cancellationToken)
	{
		bool extended = _version >= 3;
		Describe(request);

		try
		{
			return request.Name switch
			{
				SshPublicKeyWireNames.ADD => await AddAsync(request, cancellationToken).ConfigureAwait(false),
				SshPublicKeyWireNames.REMOVE => await RemoveAsync(request, cancellationToken).ConfigureAwait(false),
				SshPublicKeyWireNames.LIST => await ListAsync(request, answer, cancellationToken).ConfigureAwait(false),
				SshPublicKeyWireNames.LIST_ATTRIBUTES => ListAttributes(answer),
				SshPublicKeyWireNames.ADD_CERTIFICATE when extended => await AddCertificateAsync(request, cancellationToken).ConfigureAwait(false),
				SshPublicKeyWireNames.REMOVE_CERTIFICATE when extended => await RemoveCertificateAsync(request, cancellationToken).ConfigureAwait(false),
				SshPublicKeyWireNames.LIST_CERTIFICATES when extended => await ListCertificatesAsync(answer, cancellationToken).ConfigureAwait(false),
				SshPublicKeyWireNames.LIST_NAMESPACES when extended => await ListNamespacesAsync(answer, cancellationToken).ConfigureAwait(false),
				_ => SshPublicKeyStatus.RequestNotSupported,
			};
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			SshPublicKeyLog.RequestFailed(logger, request.Name, exception.GetType().Name);

			return SshPublicKeyStatus.GeneralFailure;
		}
	}

	// A policy that fails denies.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The policy is a plug-in, and no answer means no.")]
	private async Task<bool> AllowsAsync(Func<ISshPublicKeyAccessPolicy, ValueTask<bool>> ask)
	{
		if (options.AccessPolicy is not { } policy)
		{
			return false;
		}

		try
		{
			return await ask(policy).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			SshPublicKeyLog.PolicyFailed(logger, exception.GetType().Name);

			return false;
		}
	}

	// Without a policy, what someone else restricted, by an attribute or a time limit, is not the user's to change. A
	// comment restricts nothing, and a line of a text file usually ends with one.
	private async Task<bool> CanChangeAsync(SshAuthorizedKey stored, CancellationToken cancellationToken) =>
		options.AccessPolicy is null
			? string.Equals(stored.Owner, userName, StringComparison.Ordinal) || (stored.Expires is null && stored.Options.All(static option =>
				option.Name is SshPublicKeyWireNames.COMMENT or SshPublicKeyWireNames.COMMENT_LANGUAGE))
			: await AllowsAsync(policy => policy.CanChangeKeyAsync(userName, stored, cancellationToken)).ConfigureAwait(false);

	// The namespace of a version 3 request, taken out of its attributes. False for two, or a name that cannot be one.
	// Gap KEY-G28.
	private bool TryTakeNamespace(List<SshAuthorizedKeyOption> attributes, out string? certificateNamespace)
	{
		certificateNamespace = null;

		if (_version < 3)
		{
			return true;
		}

		string[] named = [.. attributes.Where(static attribute => attribute.Name == SshPublicKeyWireNames.NAMESPACE).Select(static attribute => attribute.Value)];

		if (named.Length == 0)
		{
			return true;
		}

		if (named is not [{ Length: > 0 } single] || single.EnumerateRunes().Count() > MAXIMUM_NAMESPACE_LENGTH || single.EnumerateRunes().Any(Rune.IsControl))
		{
			return false;
		}

		certificateNamespace = single;
		attributes.RemoveAll(static attribute => attribute.Name == SshPublicKeyWireNames.NAMESPACE);

		return true;
	}

	// A comment-language belongs to the comment just before it.
	private static bool CommentLanguagesFollow(List<SshAuthorizedKeyOption> attributes)
	{
		for (int index = 0; index < attributes.Count; index++)
		{
			if (attributes[index].Name == SshPublicKeyWireNames.COMMENT_LANGUAGE
				&& (index == 0 || attributes[index - 1].Name != SshPublicKeyWireNames.COMMENT))
			{
				return false;
			}
		}

		return true;
	}
}
