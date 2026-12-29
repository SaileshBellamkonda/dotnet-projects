// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>How messages are delimited on the stream of a session.</summary>
/// <remarks>Specification: RFC 6242 section 4.</remarks>
internal enum NetConfFraming
{
	/// <summary>Each message ends with <c>]]&gt;]]&gt;</c>. The <c>hello</c> messages always use it.</summary>
	EndOfMessage = 0,

	/// <summary>Each message is a sequence of chunks of a stated size. It is used when both peers advertise base 1.1.</summary>
	Chunked = 1,
}
