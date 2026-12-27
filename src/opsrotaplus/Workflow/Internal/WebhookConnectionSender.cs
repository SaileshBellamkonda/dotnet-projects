// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Connections;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Posts a payload through a named webhook connection.
/// </summary>
/// <remarks>
/// The connection services are resolved when a payload is sent, so that a host without webhooks need not register them.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed class WebhookConnectionSender(IServiceProvider services, IOptions<OpsRotaPlusStepsOptions> options)
{
	/// <summary>The connection type that the webhook steps send through.</summary>
	public const string CONNECTION_TYPE = "opsrotaplus-webhook";

	/// <summary>
	/// Posts a JSON payload to the address of a connection, once.
	/// </summary>
	/// <param name="connectionName">The name of the connection.</param>
	/// <param name="payload">The JSON text to post.</param>
	/// <param name="stepName">The name of the sending step, which the connection admits or refuses.</param>
	/// <param name="subject">Whom or what the call is for, by identifier or connection name.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the endpoint accepted the payload.</returns>
	/// <exception cref="InvalidOperationException">Thrown when no connection services are registered.</exception>
	/// <exception cref="NotificationFailedException">Thrown when the connection is refused or the payload is not accepted.</exception>
	public Task<bool> SendAsync(string connectionName, string payload, string? stepName, string subject, CancellationToken cancellationToken)
	{
		string? key = options.Value.WebhookServiceKey;
		IConnectionSource? source = services.GetKeyedService<IConnectionSource>(key);
		IConnectionHttpClientProvider? clients = services.GetKeyedService<IConnectionHttpClientProvider>(key);
		if (source is null || clients is null)
		{
			throw new InvalidOperationException($"No connection services are registered for the {NotificationType.Webhook} channel.");
		}

		// Anything else in the place of a name, a URL say, is not looked up and not repeated in the failure.
		bool isName = OpsRotaPlusContactResolver.IsConnectionName(connectionName);
		string shownName = isName ? connectionName : "(invalid name)";

		return NotificationCall.RunAsync(
			$"{NotificationType.Webhook} connection {shownName}",
			subject,
			async () =>
			{
				if (!isName)
				{
					throw new ConnectionException(connectionName, ConnectionFailureReason.UnknownConnection);
				}

				ConnectionDefinition connection = await source.GetForStepAsync(connectionName, stepName, cancellationToken).ConfigureAwait(false);
				if (!string.Equals(connection.Type, CONNECTION_TYPE, StringComparison.OrdinalIgnoreCase))
				{
					throw new ConnectionException(connectionName, ConnectionFailureReason.RequestRefused);
				}

				// The provider owns the client and keeps it for later calls.
				HttpClient client = await clients.GetClientAsync(connectionName, stepName, cancellationToken).ConfigureAwait(false);
				using StringContent content = new(payload, Encoding.UTF8, "application/json");
				using HttpResponseMessage response = await client.PostAsync(
					ConnectionRequestUri.Create(connectionName, client.BaseAddress!, string.Empty),
					content,
					cancellationToken).ConfigureAwait(false);

				return response.IsSuccessStatusCode ? true : throw new HttpRequestException(message: null, inner: null, response.StatusCode);
			},
			cancellationToken);
	}
}
