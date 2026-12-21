// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of what a layer above the client reads from the failure of a write whose request was handed over and never answered: the exceptions that the real exchange raises carry no flag of their own, and the runner of the operation marks them as failures after a change.
/// </summary>
/// <remarks>
/// <para>
/// The activities and the steps of the RESTCONF pack keep the code that a lost connection or a timeout after a write gets from the type of the exception, and replace every other failure of a write that is not a refusal with a code that is never repeated. They can only tell the
/// two apart through the flag of the exception that the client throws, so the flag is pinned here, through the real exchange and the real runner, with a server that never answers.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfClientAfterSendTests
{
	private static ServiceProvider Build()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<RestConfExchangeFactory>(static (options, time, authentication) => new RestConfHttpExchange(new SilentHandler(), options, time, authentication));
		_ = services.AddNetTiller(static options =>
		{
			options.DeviceType = "generic";
			options.SessionAcquireTimeout = TimeSpan.FromMilliseconds(200);
		}).UseRestConfProtocol(static options =>
		{
			options.RootPath = "/restconf";
			options.AuthenticationMode = RestConfAuthenticationMode.Basic;
			options.RequestTimeout = TimeSpan.FromMilliseconds(300);
		});
		return services.BuildServiceProvider();
	}

	private static Task<RestConfResponse> SendAsync(IRestConfClient client, string method, CancellationToken token)
	{
		DeviceTarget target = new("device.invalid") { Credentials = new DeviceCredentials("netops", "restconf-canary-password"), DeviceKey = "device.invalid" };
		RestConfPayload body = new() { Encoding = RestConfEncoding.Json, Content = """{"ex:interface":[{"name":"eth0","mtu":9000}]}""" };
		return method switch
		{
			"GET" => client.GetAsync(target, new() { Path = "ex:interfaces/interface=eth0" }, token),
			"PUT" => client.PutAsync(target, new() { Path = "ex:interfaces/interface=eth0", Body = body }, token),
			"PATCH" => client.PatchAsync(target, new() { Path = "ex:interfaces/interface=eth0", Body = body }, token),
			"POST" => client.PostAsync(target, new() { Path = "ex:interfaces", Body = body }, token),
			_ => client.DeleteAsync(target, new() { Path = "ex:interfaces/interface=eth0" }, token),
		};
	}

	/// <summary>
	/// Verifies that a write that was handed over and is never answered ends as a read timeout whose state of the device is unknown and which is not retriable, whatever the method: the flag that the exchange leaves open is set by the runner of the operation, so a layer above can read it.
	/// </summary>
	/// <param name="method">The method.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("PUT")]
	[InlineData("PATCH")]
	[InlineData("POST")]
	[InlineData("DELETE")]
	public async Task AWriteThatIsNeverAnswered_IsANonRetriableTimeoutWithAnUnknownState(string method)
	{
		await using ServiceProvider provider = Build();

		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => SendAsync(provider.GetRequiredService<IRestConfClient>(), method, TestContext.Current.CancellationToken));

		Assert.Equal(DeviceStateImpact.Unknown, failure.DeviceStateImpact);
		Assert.False(failure.IsRetriable);
	}

	/// <summary>
	/// Verifies, as the control of the test above, that a read that is never answered is the same timeout and stays retriable: the flag is the runner's mark of a write, not a property of the exception type.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task AReadThatIsNeverAnswered_IsARetriableTimeout()
	{
		await using ServiceProvider provider = Build();

		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => SendAsync(provider.GetRequiredService<IRestConfClient>(), "GET", TestContext.Current.CancellationToken));

		Assert.True(failure.IsRetriable);
	}

	// A server that takes the request and never answers it.
	private sealed class SilentHandler : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
			return new HttpResponseMessage();
		}
	}
}
