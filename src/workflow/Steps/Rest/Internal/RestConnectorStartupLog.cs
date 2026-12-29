// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Steps.Rest.Internal;

/// <summary>Writes one line for each built-in connector when the host starts, so that the running definitions can be told apart.</summary>
internal sealed partial class RestConnectorStartupLog(IEnumerable<RestConnectorRegistration> registrations, ILogger<RestConnectorStartupLog>? logger = null,
	IServiceProviderIsService? services = null) : IHostedService
{
	private readonly ILogger _logger = logger ?? (ILogger)NullLogger.Instance;

	public Task StartAsync(CancellationToken cancellationToken)
	{
		// Without them every step would fail when it first runs.
		if (services?.IsService(typeof(IConnectionHttpClientProvider)) == false)
		{
			throw new InvalidOperationException("AddRestConnector needs the connection services: call AddConnections.");
		}

		foreach (RestConnectorRegistration registration in registrations)
		{
			LogConnector(registration.Definition.Name, registration.Definition.Version, registration.Sha256);
		}

		return Task.CompletedTask;
	}

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	[LoggerMessage(EventId = 2301, Level = LogLevel.Information, Message = "REST connector {Connector} version {Version}, SHA-256 {Sha256}.")]
	private partial void LogConnector(string connector, int version, string sha256);
}
