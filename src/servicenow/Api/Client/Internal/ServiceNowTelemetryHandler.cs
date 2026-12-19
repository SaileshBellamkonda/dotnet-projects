// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.ServiceNow.Api.Client.Internal;

/// <summary>
/// Counts and times each call of a named ServiceNow HTTP client. It stands outside the retry handler, so that a call is one
/// request however often it was sent.
/// </summary>
internal sealed class ServiceNowTelemetryHandler : DelegatingHandler
{
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		long started = Stopwatch.GetTimestamp();
		HttpResponseMessage response;

		try
		{
			response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			ServiceNowTelemetry.Called(request, cancellationToken.IsCancellationRequested ? "cancelled" : "transport_error", Stopwatch.GetElapsedTime(started));
			throw;
		}

		string outcome = (int)response.StatusCode switch
		{
			>= 500 => "server_error",
			>= 400 => "client_error",
			_ => "success",
		};
		ServiceNowTelemetry.Called(request, outcome, Stopwatch.GetElapsedTime(started));

		return response;
	}
}
