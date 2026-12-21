// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// One connection to a device, which sends a request and returns the answer. The logic of the package above it knows nothing of the HTTP stack, so that a test server or a recorded session can stand in its place.
/// </summary>
internal interface IRestConfExchange : IDisposable
{
	/// <summary>Sends a request and reads the whole answer.</summary>
	/// <param name="request">The request, with a method and an <c>https</c> address.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, whatever its status. When the body of a 2xx answer to a method that changes the device cannot be read, the answer says why in <see cref="RestConfMessage.BodyFailure"/> instead of the call failing. An error status is returned without its body when the body is over the limit, and, for 401 and 403, when it cannot be read at all.</returns>
	/// <exception cref="ArgumentException">The request has no method, an address without TLS or a header that is not sent.</exception>
	/// <exception cref="DeviceConnectionException">The connection failed; a <see cref="DeviceConnectTimeoutException"/> when it was not ready in time.</exception>
	/// <exception cref="DeviceReadTimeoutException">The device did not answer in time.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The body of an answer that is no error is larger than the limit.</exception>
	Task<RestConfMessage> SendAsync(RestConfMessage request, CancellationToken cancellationToken);
}
