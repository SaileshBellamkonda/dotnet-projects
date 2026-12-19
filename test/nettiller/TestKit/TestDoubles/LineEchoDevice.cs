// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// The device of the endpoint contract over a channel: it answers each line with the same line in upper case, and counts what reaches it. The server side of a test feeds it.
/// </summary>
internal sealed class LineEchoDevice : LoopbackDeviceBase
{
	/// <summary>Counts a connection: a channel that a client opened.</summary>
	internal void Connected() => NoteConnection();

	/// <summary>Counts a request and answers it.</summary>
	/// <param name="request">The line, without its end.</param>
	/// <returns>The reply line, without its end.</returns>
	internal string Answer(string request)
	{
		NoteRequest(request);
		return request.ToUpperInvariant();
	}
}
