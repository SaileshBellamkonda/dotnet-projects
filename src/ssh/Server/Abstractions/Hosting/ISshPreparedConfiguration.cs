// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>A configuration of a server that passed its checks and is not yet in use.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshPreparedConfiguration : IAsyncDisposable
{
	/// <summary>Uses the configuration, as a whole, for the connections accepted from now on.</summary>
	/// <remarks>
	/// Connections that exist keep theirs. A server that was never started changes nothing and reports success.
	/// </remarks>
	/// <returns>
	/// <see langword="false"/> when the server drains or has stopped, so that the configuration was dropped.
	/// </returns>
	bool Apply();
}
