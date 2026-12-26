// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>A network process ended because it could not take or prove the identity of the service account.</summary>
/// <remarks>
/// <para>The name of this type is what the audit record of the connection says.</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshNetworkIdentityException : IOException
{
	public SshNetworkIdentityException()
		: base("The network process could not take the identity of the service account.")
	{
	}

	public SshNetworkIdentityException(string message)
		: base(message)
	{
	}

	public SshNetworkIdentityException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	public SshNetworkIdentityException(string message, int hresult)
		: base(message, hresult)
	{
	}
}
