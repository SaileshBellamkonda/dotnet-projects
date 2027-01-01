// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace GoldBull.OpsRotaPlus.CustomNotifier;

/// <summary>
/// What stands in for the SMS gateway of a vendor: it listens on this machine, checks the key, refuses numbers that begin
/// with <c>+000</c> and keeps what it was sent.
/// </summary>
internal sealed class StandInGateway : IAsyncDisposable
{
	private readonly WebApplication _app;

	private readonly ConcurrentQueue<GatewayMessage> _received;

	private StandInGateway(WebApplication app, ConcurrentQueue<GatewayMessage> received, Uri address, string apiKey)
	{
		_app = app;
		_received = received;
		Address = address;
		ApiKey = apiKey;
	}

	/// <summary>Gets where the gateway listens.</summary>
	public Uri Address { get; }

	/// <summary>Gets the key it asks for, made up at start.</summary>
	public string ApiKey { get; }

	/// <summary>Gets the messages it accepted, oldest first.</summary>
	public IReadOnlyList<GatewayMessage> Received => [.. _received];

	/// <summary>Starts the gateway on a free port.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the running gateway, which the caller disposes.</returns>
	public static async Task<StandInGateway> StartAsync(CancellationToken cancellationToken = default)
	{
		string apiKey = Guid.NewGuid().ToString("N");
		ConcurrentQueue<GatewayMessage> received = new();

		WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();
		WebApplication app = builder.Build();

		app.MapPost("/messages", (GatewayMessage message, HttpRequest request) =>
		{
			if (request.Headers[GatewaySmsService.KEY_HEADER] != apiKey)
			{
				return Results.Unauthorized();
			}

			if (message.To.StartsWith("+000", StringComparison.Ordinal))
			{
				return Results.Ok(new GatewayReceipt(Id: null, Accepted: false));
			}

			received.Enqueue(message);
			return Results.Ok(new GatewayReceipt(Guid.NewGuid().ToString("N"), Accepted: true));
		});

		await app.StartAsync(cancellationToken).ConfigureAwait(false);
		string address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
		return new StandInGateway(app, received, new Uri(address), apiKey);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _app.DisposeAsync();
}
