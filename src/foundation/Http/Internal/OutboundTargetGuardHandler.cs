// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http.Internal;

/// <summary>
/// Refuses a request by the target that it names, before anything is sent: a blocked IP literal, <c>localhost</c> or the name of a metadata service. Behind a
/// proxy this is all that can be checked, since the proxy resolves the name.
/// </summary>
/// <param name="connector">The guard of the client.</param>
internal sealed class OutboundTargetGuardHandler(OutboundConnector connector) : DelegatingHandler
{
	// Google Cloud: https://cloud.google.com/compute/docs/metadata/querying-metadata
	private static readonly string[] _metadataNames = ["metadata.google.internal", "metadata.goog"];

	/// <inheritdoc />
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		Guard(request);
		try
		{
			return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch (HttpRequestException ex) when (IsBlocked(ex))
		{
			// The exception that wraps a refused connection names the host and the port.
			throw new OutboundAddressBlockedException();
		}
	}

	/// <inheritdoc />
	protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		Guard(request);
		try
		{
			return base.Send(request, cancellationToken);
		}
		catch (HttpRequestException ex) when (IsBlocked(ex))
		{
			throw new OutboundAddressBlockedException();
		}
	}

	private static bool IsBlocked(Exception exception)
	{
		for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
		{
			if (cause is OutboundAddressBlockedException)
			{
				return true;
			}
		}

		return false;
	}

	private void Guard(HttpRequestMessage request)
	{
		// HTTP/3 opens its connections itself and not through the connect callback, so no request may use it.
		if (request.Version.Major >= 3)
		{
			// An exact version 2 would fail on a service that speaks version 1.1 only.
			request.Version = HttpVersion.Version20;
			request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
		}
		else if (request.VersionPolicy == HttpVersionPolicy.RequestVersionOrHigher)
		{
			request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
		}

		// A request without an absolute address is refused by the handler below.
		if (request.RequestUri is not { IsAbsoluteUri: true } target)
		{
			return;
		}

		// An IP literal with a dot behind it is a name to Uri, and still the address to whoever connects
		string name = target.IdnHost.TrimEnd('.');
		if (IPAddress.TryParse(name, out IPAddress? address))
		{
			if (OutboundAddressGuard.IsBlocked(address, connector.AllowPrivate, connector.AllowLoopback))
			{
				throw new OutboundAddressBlockedException();
			}

			return;
		}

		bool unreadable = target.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6;
		bool local = name.Equals("localhost", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
		if (unreadable || (local && !connector.AllowLoopback) || _metadataNames.Contains(name, StringComparer.OrdinalIgnoreCase))
		{
			throw new OutboundAddressBlockedException();
		}
	}
}
