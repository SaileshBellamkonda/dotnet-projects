// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// Limits a socket of an agent, and the directory it is in, to their owner.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="SshUnixAgentListener"/> uses the file modes of the system. An implementation can add to that, such as a
/// security label.
/// </para>
/// <para>
/// Specification: RFC 9987 section 10.
/// </para>
/// </remarks>
public interface ISshAgentAccessControl
{
	/// <summary>Limits a file or a directory to its owner.</summary>
	/// <param name="path">What to limit; it exists.</param>
	/// <remarks>Any exception means the access could not be limited, and the endpoint is then not opened.</remarks>
	void LimitToOwner(string path);
}
