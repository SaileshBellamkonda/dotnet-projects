// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Protocol.Packets;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The server side of one channel of the subsystem. It acts on the keys and certificates of one user only.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 sections 3 to 5; RFC 7076 sections 3 to 6.
/// </para>
/// </remarks>
internal sealed partial class SshPublicKeyServerSession(
	string userName,
	int offeredVersion,
	SshPublicKeySubsystemOptions options,
	ISshAuthorizedKeyStore keys,
	ISshRegistry registry,
	SshPublicKeyGates gates,
	ILogger? logger,
	ISshAuditRecorder? audit = null)
{
	private const int LOWEST_VERSION = 2;
	private const int MAXIMUM_NAMESPACE_LENGTH = 300;

	private int _version;

	public async Task RunAsync(Stream stream, CancellationToken cancellationToken)
	{
		await SshPublicKeyPackets.WriteAsync(stream, SshPublicKeyPackets.Version(offeredVersion), cancellationToken).ConfigureAwait(false);

		// Gap KEY-G6.
		if (await SshPublicKeyPackets.ReadAsync(stream, options.MaximumPacketLength, cancellationToken).ConfigureAwait(false) is not { } first)
		{
			return;
		}

		uint? asked = PeerVersion(first);

		if (asked is null or < LOWEST_VERSION)
		{
			// Gap KEY-G16.
			SshPublicKeyStatus refusal = asked is null ? SshPublicKeyStatus.GeneralFailure : SshPublicKeyStatus.VersionNotSupported;
			await SendStatusAsync(stream, refusal, cancellationToken).ConfigureAwait(false);

			return;
		}

		_version = (int)Math.Min(asked.Value, (uint)offeredVersion);

		while (await SshPublicKeyPackets.ReadAsync(stream, options.MaximumPacketLength, cancellationToken).ConfigureAwait(false) is { } packet)
		{
			List<ArrayBufferWriter<byte>> answer = [];
			SshPublicKeyStatus status = await AnswerAsync(packet, answer, cancellationToken).ConfigureAwait(false);

			if (status == SshPublicKeyStatus.Success)
			{
				foreach (ArrayBufferWriter<byte> entry in answer)
				{
					await SshPublicKeyPackets.WriteAsync(stream, entry, cancellationToken).ConfigureAwait(false);
				}
			}

			await SendStatusAsync(stream, status, cancellationToken).ConfigureAwait(false);
		}
	}

	// The version of a version packet, or null for anything else.
	private static uint? PeerVersion(ReadOnlySpan<byte> packet)
	{
		try
		{
			SshDataReader reader = new(packet);

			return reader.ReadName() == SshPublicKeyWireNames.VERSION ? reader.ReadUInt32() : null;
		}
		catch (SshException)
		{
			return null;
		}
	}

	// The description says no more than the code: nothing of the request is echoed.
	private static ValueTask SendStatusAsync(Stream stream, SshPublicKeyStatus status, CancellationToken cancellationToken) =>
		SshPublicKeyPackets.WriteAsync(stream, SshPublicKeyPackets.Status(status, status.ToString()), cancellationToken);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A store that fails fails the request, not the subsystem.")]
	private async Task<SshPublicKeyStatus> DispatchAsync(byte[] packet, List<ArrayBufferWriter<byte>> answer, CancellationToken cancellationToken)
	{
		SshPublicKeyRequest request;

		try
		{
			request = SshPublicKeyRequest.Parse(packet, _version, options.MaximumAttributesPerRequest);
		}
		catch (SshException)
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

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

	// Without a policy, what someone else restricted, by an attribute or a time limit, is not the user's to change.
	private async Task<bool> CanChangeAsync(SshAuthorizedKey stored, CancellationToken cancellationToken) =>
		options.AccessPolicy is null
			? string.Equals(stored.Owner, userName, StringComparison.Ordinal) || (stored.Options.Count == 0 && stored.Expires is null)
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
