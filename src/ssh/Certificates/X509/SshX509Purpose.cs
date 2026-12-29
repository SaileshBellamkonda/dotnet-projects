// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// What a certificate is used for, which decides the extended key usage it may carry.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 section 2.2.2.
/// </para>
/// </remarks>
public enum SshX509Purpose
{
	/// <summary>A user authenticates. A present extended key usage names <c>1.3.6.1.5.5.7.3.21</c>.</summary>
	UserAuthentication = 0,

	/// <summary>A server proves its host key. A present extended key usage names <c>1.3.6.1.5.5.7.3.22</c>.</summary>
	ServerAuthentication = 1,
}
