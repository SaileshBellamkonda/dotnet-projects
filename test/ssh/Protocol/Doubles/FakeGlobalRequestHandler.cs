// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A global request handler as a consumer would supply one.</summary>
internal sealed class FakeGlobalRequestHandler(string requestName) : ISshGlobalRequestHandler
{
	public string RequestName => requestName;

	public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) => throw new InvalidOperationException("Not used by these tests.");
}
