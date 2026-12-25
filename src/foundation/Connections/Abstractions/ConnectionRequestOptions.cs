// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>The options that a caller can set on one request of a connection, through <see cref="HttpRequestMessage.Options"/>.</summary>
public static class ConnectionRequestOptions
{
	/// <summary>Gets the key of the retry mode.</summary>
	public static HttpRequestOptionsKey<ConnectionRetryMode> RetryMode { get; } = new("GoldBull.Connections.RetryMode");

	/// <summary>Gets the key of the idempotency key, which lets the connection repeat a write.</summary>
	public static HttpRequestOptionsKey<string> IdempotencyKey { get; } = new("GoldBull.Connections.IdempotencyKey");

	/// <summary>Gets the key of the time limit of the request.</summary>
	public static HttpRequestOptionsKey<TimeSpan> Timeout { get; } = new("GoldBull.Connections.Timeout");

	/// <summary>Gets the key of the response size limit in bytes; the limit of the connection still applies.</summary>
	public static HttpRequestOptionsKey<long> MaxResponseBytes { get; } = new("GoldBull.Connections.MaxResponseBytes");

	/// <summary>Gets the key that asks for the response body to be streamed instead of buffered.</summary>
	public static HttpRequestOptionsKey<bool> Streaming { get; } = new("GoldBull.Connections.Streaming");
}
