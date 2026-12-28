// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>The reads and <c>kill-session</c> (RFC 6241 sections 7.1, 7.7 and 7.9).</content>
internal sealed partial class NetConfSession
{
	/// <summary>Reads the running configuration and the state data.</summary>
	/// <param name="filter">What to select, or <see langword="null"/> for everything.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the data element and the warnings.</returns>
	/// <exception cref="DeviceUnsupportedException">The server did not advertise what the filter needs; nothing is sent.</exception>
	internal Task<NetConfResult> GetAsync(NetConfFilter? filter = null, CancellationToken cancellationToken = default) =>
		ReadAsync("get", source: null, filter, cancellationToken);

	/// <summary>Reads the configuration of a datastore.</summary>
	/// <param name="source">The datastore.</param>
	/// <param name="filter">What to select, or <see langword="null"/> for everything.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the data element and the warnings.</returns>
	/// <exception cref="DeviceUnsupportedException">The server did not advertise the datastore or what the filter needs; nothing is sent.</exception>
	internal async Task<NetConfResult> GetConfigAsync(NetConfDatastore source, NetConfFilter? filter = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireDatastore(Capabilities, source);
		return await ReadAsync("get-config", source.ElementName(), filter, cancellationToken).ConfigureAwait(false);
	}

	private async Task<NetConfResult> ReadAsync(string operation, string? source, NetConfFilter? filter, CancellationToken cancellationToken)
	{
		filter?.Validate(_options.MaxMessageBytes);
		if (filter?.XPath is not null)
		{
			NetConfCapabilityGate.RequireXPath(Capabilities);
		}

		NetConfReply reply = await SendRpcAsync(
			writer =>
			{
				writer.WriteStartElement(operation, NetConfNamespaces.BASE);
				if (source is not null)
				{
					writer.WriteStartElement("source", NetConfNamespaces.BASE);
					WriteElement(writer, source);
					writer.WriteEndElement();
				}

				filter?.Write(writer);
				writer.WriteEndElement();
			},
			changes: false,
			cancellationToken).ConfigureAwait(false);

		if (reply.Errors.Any(static error => error.Severity == NetConfErrorSeverity.Error))
		{
			throw NetConfErrorMapper.Map(reply.Errors, operation);
		}

		if (reply.Data is null)
		{
			await BreakAsync().ConfigureAwait(false);
			throw new DeviceProtocolException("The reply of the NETCONF server holds no data.");
		}

		return new() { Xml = reply.Data, Errors = reply.Errors };
	}
}
