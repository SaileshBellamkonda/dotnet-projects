// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Dns;

/// <summary>
/// How SSHFP verification combines with other sources of trust.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4255 section 2.2; RFC 4251 section 4.1.
/// </para>
/// </remarks>
public sealed class SshSshfpOptions
{
	/// <summary>Gets or sets which source is asked first.</summary>
	/// <value>The default is <see cref="SshSshfpOrder.LocalFirst"/>.</value>
	public SshSshfpOrder Order { get; set; } = SshSshfpOrder.LocalFirst;

	/// <summary>Gets or sets whether a key that no source verifies is refused outright.</summary>
	/// <value>
	/// With <see langword="true"/> such a key is <see cref="SshHostKeyDecision.Rejected"/>, so that no policy for
	/// unknown keys is asked. The default is <see langword="false"/>.
	/// </value>
	public bool IsStrict { get; set; }

	/// <summary>Gets or sets how long a lookup may take.</summary>
	/// <value>The default is 5 seconds (GoldBull design). A lookup that takes longer gives no result.</value>
	public TimeSpan LookupTimeout { get; set; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets or sets the most records an answer may hold.</summary>
	/// <value>The default is 64 (GoldBull design). An answer with more gives no result.</value>
	public int MaximumRecords { get; set; } = 64;
}
