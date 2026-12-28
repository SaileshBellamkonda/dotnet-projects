// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>What a connection of type <c>ftp</c> says about its server, with the secret references read.</summary>
/// <remarks>Not a record: the text of a record would hold the password.</remarks>
internal sealed class FtpConnectionSettings
{
	/// <summary>Gets the server.</summary>
	public required string Host { get; init; }

	/// <summary>Gets the port of the control connection.</summary>
	public required int Port { get; init; }

	/// <summary>Gets the user name.</summary>
	public required string UserName { get; init; }

	/// <summary>Gets the password.</summary>
	public required string Password { get; init; }

	/// <summary>Gets where TLS starts.</summary>
	public required FtpTlsMode Tls { get; init; }

	/// <summary>Gets the SHA-256 thumbprint of the only server certificate that is accepted.</summary>
	/// <value><see langword="null"/> to accept what the operating system trusts.</value>
	public string? CertificateThumbprint { get; init; }
}
