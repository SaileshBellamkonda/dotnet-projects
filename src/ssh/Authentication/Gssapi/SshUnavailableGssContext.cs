// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>A context that the system could not make: its first step fails.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshUnavailableGssContext : ISshGssContext
{
	private bool _failed;

	/// <summary>Gets the step that says the system has no GSS-API to give.</summary>
	public static SshGssStep Failure => new() { Error = new SshGssError { Message = "GSS-API is not available on this system." } };

	public bool IsCompleted => false;

	public bool HasIntegrity => false;

	public bool HasMutualAuthentication => false;

	public string? PeerName => null;

	public SshGssStep ProcessToken(ReadOnlySpan<byte> inputToken)
	{
		if (_failed)
		{
			throw new InvalidOperationException("The context has failed.");
		}

		_failed = true;

		return Failure;
	}

	public byte[] ComputeIntegrityCode(ReadOnlySpan<byte> data) => throw NotEstablished();

	public bool VerifyIntegrityCode(ReadOnlySpan<byte> data, ReadOnlySpan<byte> integrityCode) => throw NotEstablished();

	public void Dispose()
	{
		// Nothing is held.
	}

	private static InvalidOperationException NotEstablished() => new("The context is not established.");
}
