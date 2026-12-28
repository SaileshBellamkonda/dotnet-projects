// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>How a session behaves whatever its connection says. The steps use <see cref="Default"/>; only a test uses other values.</summary>
internal sealed record FtpSessionRules
{
	/// <summary>Gets what the steps use.</summary>
	public static FtpSessionRules Default { get; } = new();

	/// <summary>Gets how long a server may be silent before the step gives up.</summary>
	/// <remarks>
	/// It is no limit on a whole transfer: each reply, each piece of content and each opening of a connection has this long. The reply that
	/// ends an upload comes only when the server has what was still on the way, which a slow link does not manage in a few seconds.
	/// </remarks>
	public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromSeconds(60);

	/// <summary>Gets what the operating system says about a certificate, given what it found.</summary>
	/// <remarks>A test cannot make the system trust a certificate of its own, so it says here what the system would.</remarks>
	public Func<SslPolicyErrors, SslPolicyErrors> SystemVerdict { get; init; } = static errors => errors;
}
