// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>Which attempts of a request the connection may repeat.</summary>
public enum ConnectionRetryMode
{
	/// <summary>Repeat a safe method, or a request that carries an idempotency key.</summary>
	Default,

	/// <summary>Send the request once.</summary>
	Never,

	/// <summary>Like <see cref="Default"/>, and repeat a write too when the service refuses it because of a rate limit.</summary>
	RateLimitOnly,
}
