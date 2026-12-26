// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.PublicKeys;

/// <content>The requests of version 3 for certificates and namespaces.</content>
/// <remarks>
/// <para>
/// Specification: RFC 7076 sections 4 and 6.
/// </para>
/// </remarks>
internal sealed partial class SshPublicKeyServerSession
{
	private async Task<SshPublicKeyStatus> AddCertificateAsync(SshPublicKeyRequest request, CancellationToken cancellationToken)
	{
		if (options.CertificateStore is not { } certificates)
		{
			return SshPublicKeyStatus.RequestNotSupported;
		}

		List<SshAuthorizedKeyOption> attributes = request.Attributes;

		if (!TryTakeNamespace(attributes, out string? certificateNamespace) || certificateNamespace is null)
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		// Nothing here applies a restriction to a certificate, so only its comment can be asked for as critical.
		if (attributes.Any(static attribute => attribute.IsCritical
			&& attribute.Name is not (SshPublicKeyWireNames.COMMENT or SshPublicKeyWireNames.COMMENT_LANGUAGE)))
		{
			return SshPublicKeyStatus.AttributeNotSupported;
		}

		if (!CommentLanguagesFollow(attributes))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		if (!await AllowsAsync(policy => policy.CanManageCertificatesAsync(userName, certificateNamespace, cancellationToken)).ConfigureAwait(false))
		{
			return SshPublicKeyStatus.ActionNotAuthorized;
		}

		if (!options.CertificateFormats.Contains(request.Format))
		{
			return SshPublicKeyStatus.CertificateNotSupported;
		}

		using IDisposable gate = await gates.EnterAsync(userName, cancellationToken).ConfigureAwait(false);

		if (!await NamespaceExistsAsync(certificateNamespace, cancellationToken).ConfigureAwait(false)
			&& !await AllowsAsync(policy => policy.CanCreateNamespaceAsync(userName, certificateNamespace, cancellationToken)).ConfigureAwait(false))
		{
			return SshPublicKeyStatus.CannotCreateNamespace;
		}

		IReadOnlyList<SshPublicKeyCertificate> held = await certificates.FindAsync(userName, cancellationToken).ConfigureAwait(false);

		if (held.Any(certificate => IsSame(certificate, request, certificateNamespace)))
		{
			if (!request.Overwrite)
			{
				return SshPublicKeyStatus.CertificateAlreadyPresent;
			}
		}
		else if (held.Count >= options.MaximumCertificatesPerUser)
		{
			return SshPublicKeyStatus.StorageExceeded;
		}

		SshPublicKeyCertificate added = new()
		{
			Format = request.Format,
			Blob = request.Blob,
			Namespace = certificateNamespace,
			Attributes = attributes,
		};

		if (!await TryRecordChangeAsync(cancellationToken).ConfigureAwait(false))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		await certificates.AddAsync(userName, added, cancellationToken).ConfigureAwait(false);

		return SshPublicKeyStatus.Success;
	}

	private async Task<SshPublicKeyStatus> RemoveCertificateAsync(SshPublicKeyRequest request, CancellationToken cancellationToken)
	{
		if (options.CertificateStore is not { } certificates)
		{
			return SshPublicKeyStatus.RequestNotSupported;
		}

		if (!TryTakeNamespace(request.Attributes, out string? certificateNamespace) || certificateNamespace is null)
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		// Asked before the look-up, so that the answer does not say what a namespace holds.
		if (!await AllowsAsync(policy => policy.CanManageCertificatesAsync(userName, certificateNamespace, cancellationToken)).ConfigureAwait(false))
		{
			return SshPublicKeyStatus.ActionNotAuthorized;
		}

		using IDisposable gate = await gates.EnterAsync(userName, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<SshPublicKeyCertificate> held = await certificates.FindAsync(userName, cancellationToken).ConfigureAwait(false);
		SshPublicKeyCertificate? stored = held.FirstOrDefault(certificate => IsSame(certificate, request, certificateNamespace));

		if (stored is null)
		{
			return SshPublicKeyStatus.CertificateNotFound;
		}

		if (!await TryRecordChangeAsync(cancellationToken).ConfigureAwait(false))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		return await certificates.RemoveAsync(userName, stored, cancellationToken).ConfigureAwait(false)
			? SshPublicKeyStatus.Success
			: SshPublicKeyStatus.CertificateNotFound;
	}

	private async Task<SshPublicKeyStatus> ListCertificatesAsync(List<ArrayBufferWriter<byte>> answer, CancellationToken cancellationToken)
	{
		if (options.CertificateStore is not { } certificates)
		{
			return SshPublicKeyStatus.RequestNotSupported;
		}

		foreach (SshPublicKeyCertificate certificate in await certificates.FindAsync(userName, cancellationToken).ConfigureAwait(false))
		{
			answer.Add(Entry(
				SshPublicKeyWireNames.CERTIFICATE,
				certificate.Format,
				certificate.Blob.Span,
				[
					new SshAuthorizedKeyOption(SshPublicKeyWireNames.NAMESPACE, certificate.Namespace, false),
					.. certificate.Attributes.Where(static attribute => attribute.Name != SshPublicKeyWireNames.NAMESPACE),
				]));
		}

		return SshPublicKeyStatus.Success;
	}

	// The default namespace, those the user has certificates in and those the policy lets the user manage.
	private async Task<SshPublicKeyStatus> ListNamespacesAsync(List<ArrayBufferWriter<byte>> answer, CancellationToken cancellationToken)
	{
		List<string> visible = [SshPublicKeySubsystemNames.DEFAULT_NAMESPACE];

		if (options.CertificateStore is { } certificates)
		{
			HashSet<string> own = [.. (await certificates.FindAsync(userName, cancellationToken).ConfigureAwait(false)).Select(static one => one.Namespace)];

			foreach (string existing in await certificates.GetNamespacesAsync(cancellationToken).ConfigureAwait(false))
			{
				if (own.Contains(existing)
					|| await AllowsAsync(policy => policy.CanManageCertificatesAsync(userName, existing, cancellationToken)).ConfigureAwait(false))
				{
					visible.Add(existing);
				}
			}
		}

		foreach (string certificateNamespace in visible.Distinct(StringComparer.Ordinal))
		{
			ArrayBufferWriter<byte> packet = SshPublicKeyPackets.Start(SshPublicKeyWireNames.NAMESPACE);
			new SshDataWriter(packet).WriteString(certificateNamespace);
			answer.Add(packet);
		}

		return SshPublicKeyStatus.Success;
	}

	private async Task<bool> NamespaceExistsAsync(string certificateNamespace, CancellationToken cancellationToken) =>
		certificateNamespace == SshPublicKeySubsystemNames.DEFAULT_NAMESPACE
		|| (options.CertificateStore is { } certificates
			&& (await certificates.GetNamespacesAsync(cancellationToken).ConfigureAwait(false)).Contains(certificateNamespace, StringComparer.Ordinal));

	private static bool IsSame(SshPublicKeyCertificate certificate, SshPublicKeyRequest request, string certificateNamespace) =>
		certificate.Namespace == certificateNamespace && certificate.Format == request.Format && certificate.Blob.Span.SequenceEqual(request.Blob);
}
