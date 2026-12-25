// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Pipeline;

/// <summary>
/// Rewrites every failure below it of a connection whose address is a secret, without the message and the inner exceptions, which can name the
/// address.
/// </summary>
/// <param name="connectionName">The connection.</param>
internal sealed class HiddenFailureHandler(string connectionName) : DelegatingHandler
{
	/// <inheritdoc />
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure of the transport can quote the address.")]
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		try
		{
			return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw new OperationCanceledException(cancellationToken);
		}
		catch (Exception exception) when (exception is not (ConnectionException or InvalidOperationException))
		{
			// An InvalidOperationException of this pipeline names a setting that is wrong and never its value
			throw new ConnectionException(connectionName, ConnectionFailureReason.Unreachable)
			{
				StatusCode = (int?)(exception as HttpRequestException)?.StatusCode,
			};
		}
	}

	/// <inheritdoc />
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken) =>
		throw new NotSupportedException("The client of a connection sends asynchronously only.");
}
