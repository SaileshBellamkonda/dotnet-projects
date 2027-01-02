// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Json;

using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.CustomNotifier;

/// <summary>How to reach the gateway.</summary>
internal sealed class GatewaySmsOptions
{
	/// <summary>Gets or sets the address of the gateway: https, or http on this machine.</summary>
	public Uri? BaseAddress { get; set; }

	/// <summary>Gets or sets the key the gateway knows the caller by. Keep it in a secret store.</summary>
	public string? ApiKey { get; set; }
}

/// <summary>
/// Sends SMS through an HTTP gateway. It follows the adapters of OpsRotaPlus: the id of the gateway when the message is
/// accepted, <see langword="null"/> when the gateway says it is not, and an exception for every other failure. It logs
/// neither numbers nor texts.
/// </summary>
/// <param name="clients">Makes the client of the gateway.</param>
/// <param name="options">Where the gateway is.</param>
/// <param name="optionsName">The name of the options.</param>
/// <param name="clientName">The name of the client.</param>
internal sealed class GatewaySmsService(
	IHttpClientFactory clients, IOptionsMonitor<GatewaySmsOptions> options, string optionsName, string clientName)
	: IOpsRotaPlusSmsNotificationService
{
	/// <summary>The header that carries the key of the caller.</summary>
	public const string KEY_HEADER = "X-Gateway-Key";

	/// <inheritdoc/>
	public async Task<string?> SendSmsAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumber);
		ArgumentException.ThrowIfNullOrWhiteSpace(message);

		GatewaySmsOptions gateway = options.Get(optionsName);
		using HttpClient client = clients.CreateClient(clientName);
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri(gateway.BaseAddress!, "/messages"))
		{
			Content = JsonContent.Create(new GatewayMessage(phoneNumber, message)),
		};
		request.Headers.Add(KEY_HEADER, gateway.ApiKey);

		using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
		response.EnsureSuccessStatusCode();

		GatewayReceipt? receipt = await response.Content.ReadFromJsonAsync<GatewayReceipt>(cancellationToken).ConfigureAwait(false);
		return receipt is { Accepted: true } ? receipt.Id : null;
	}
}

/// <summary>What the gateway is sent.</summary>
/// <param name="To">The phone number.</param>
/// <param name="Text">The text.</param>
internal sealed record GatewayMessage(string To, string Text);

/// <summary>What the gateway answers.</summary>
/// <param name="Id">The identifier the gateway gave the message.</param>
/// <param name="Accepted">Whether it will try to deliver the message.</param>
internal sealed record GatewayReceipt(string? Id, bool Accepted);

/// <summary>Registers the adapter the way the adapters of OpsRotaPlus are registered.</summary>
internal static class GatewaySmsServiceCollectionExtensions
{
	/// <summary>Adds the adapter. Without a key, the first adapter registered for the contract wins.</summary>
	/// <param name="services">The services.</param>
	/// <param name="configure">Sets the options.</param>
	/// <param name="serviceKey">The key of a second adapter of the same contract, or <see langword="null"/>.</param>
	/// <returns>The services.</returns>
	public static IServiceCollection AddGatewaySms(this IServiceCollection services, Action<GatewaySmsOptions> configure, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(configure);

		string name = serviceKey ?? Options.DefaultName;
		string clientName = $"GatewaySms{serviceKey}";

		services.AddOptions<GatewaySmsOptions>(name)
			.Configure(configure)
			.Validate(
				static options => options.BaseAddress is { IsAbsoluteUri: true } address
					&& (address.Scheme == Uri.UriSchemeHttps || (address.Scheme == Uri.UriSchemeHttp && address.IsLoopback)),
				"BaseAddress must be an https address, or an http address of this machine.")
			.Validate(static options => !string.IsNullOrWhiteSpace(options.ApiKey), "ApiKey is required.")
			.ValidateOnStart();

		services.AddHttpClient(clientName, static client => client.Timeout = TimeSpan.FromSeconds(15));

		GatewaySmsService Create(IServiceProvider provider) => new(
			provider.GetRequiredService<IHttpClientFactory>(),
			provider.GetRequiredService<IOptionsMonitor<GatewaySmsOptions>>(),
			name,
			clientName);

		if (serviceKey is null)
		{
			services.TryAddSingleton<IOpsRotaPlusSmsNotificationService>(Create);
		}
		else
		{
			services.TryAddKeyedSingleton<IOpsRotaPlusSmsNotificationService>(serviceKey, (provider, _) => Create(provider));
		}

		return services;
	}
}
