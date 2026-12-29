// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The <c>message-id</c> values of one session: a decimal counter, which the server echoes as the opaque string it is (RFC 6241 sections 4.1 and 4.2).</summary>
internal sealed class NetConfMessageId
{
	private long _last;

	/// <summary>Takes the next id.</summary>
	/// <returns>An id that the session did not use before.</returns>
	internal string Next() => Interlocked.Increment(ref _last).ToString(CultureInfo.InvariantCulture);
}
