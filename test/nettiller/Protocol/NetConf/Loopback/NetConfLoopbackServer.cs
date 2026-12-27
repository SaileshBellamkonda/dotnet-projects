// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// A NETCONF server in memory, written from the specification text. It shares no class with the client, so that a mistake of both cannot pass a test.
/// </summary>
/// <remarks>Specification: RFC 6241 and RFC 6242. This is the shell: the server is not written yet.</remarks>
internal sealed class NetConfLoopbackServer : LoopbackDeviceBase
{
	/// <summary>Serves one session over the stream of the server end until the session ends.</summary>
	/// <param name="stream">The stream of the server end.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that ends with the session.</returns>
	public Task ServeAsync(Stream stream, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(stream);
		NoteConnection();
		throw new NotImplementedException();
	}
}
