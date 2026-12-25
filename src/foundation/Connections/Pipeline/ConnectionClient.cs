// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.Pipeline;

/// <summary>
/// The client of one connection. Every step that uses the connection gets the same instance, so disposing it does nothing; the provider closes it.
/// </summary>
/// <param name="pipeline">The handlers of the connection.</param>
internal sealed class ConnectionClient(HttpMessageHandler pipeline) : HttpClient(pipeline)
{
	/// <summary>Closes the client and its handlers.</summary>
	public void Close() => base.Dispose(disposing: true);

	/// <inheritdoc />
	[SuppressMessage("Usage", "CA2215:Dispose methods should call base class dispose", Justification = "A step that disposes the shared client must not close it for the others.")]
	protected override void Dispose(bool disposing)
	{
	}
}
