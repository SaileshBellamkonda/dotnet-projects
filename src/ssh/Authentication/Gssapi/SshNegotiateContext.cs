// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.ComponentModel;
using System.Net.Security;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// A security context over <see cref="NegotiateAuthentication"/>.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4462 sections 2.1 and 3.4 to 3.6.
/// </para>
/// </remarks>
internal sealed class SshNegotiateContext(NegotiateAuthentication authentication) : ISshGssContext
{
	private bool _failed;

	public bool IsCompleted { get; private set; }

	public bool HasIntegrity => IsCompleted && authentication.IsSigned;

	public bool HasMutualAuthentication => IsCompleted && authentication.IsMutuallyAuthenticated;

	public string? PeerName => IsCompleted ? authentication.RemoteIdentity.Name : null;

	public SshGssStep ProcessToken(ReadOnlySpan<byte> inputToken)
	{
		if (IsCompleted || _failed)
		{
			throw new InvalidOperationException("The context is established already or has failed.");
		}

		byte[]? token;
		NegotiateAuthenticationStatusCode status;

		try
		{
			token = authentication.GetOutgoingBlob(inputToken, out status);
		}
		catch (Exception exception) when (exception is PlatformNotSupportedException or DllNotFoundException
			or EntryPointNotFoundException or TypeInitializationException or Win32Exception)
		{
			_failed = true;

			return new SshGssStep { Error = new SshGssError { Message = "GSS-API is not available on this system." } };
		}

		if (status == NegotiateAuthenticationStatusCode.Completed)
		{
			IsCompleted = true;
		}
		else if (status != NegotiateAuthenticationStatusCode.ContinueNeeded)
		{
			_failed = true;

			return new SshGssStep { OutputToken = token, Error = new SshGssError { Message = $"The Kerberos context failed with status {status}." } };
		}

		return new SshGssStep { OutputToken = token };
	}

	public byte[] ComputeIntegrityCode(ReadOnlySpan<byte> data)
	{
		ThrowWithoutIntegrity();
		ArrayBufferWriter<byte> code = new();
		authentication.ComputeIntegrityCheck(data, code);

		return code.WrittenSpan.ToArray();
	}

	public bool VerifyIntegrityCode(ReadOnlySpan<byte> data, ReadOnlySpan<byte> integrityCode)
	{
		ThrowWithoutIntegrity();

		return authentication.VerifyIntegrityCheck(data, integrityCode);
	}

	public void Dispose() => authentication.Dispose();

	private void ThrowWithoutIntegrity()
	{
		if (!HasIntegrity)
		{
			throw new InvalidOperationException("The context is not established or protects no integrity.");
		}
	}
}
