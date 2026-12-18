// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves which URLs <see cref="OpsRotaPlusWebhookNotificationService"/> refuses under <see cref="OpsRotaPlusWebhookOptions"/>, and that the
/// registration hands those options to the service and to its HTTP client.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Mirrors the webhookUrl parameter of the service, which is deliberately a string.")]
public sealed class OpsRotaPlusWebhookRestrictionTests
{
	private const string SECRET = "SECRET-TOKEN";

	[Fact]
	public async Task SendWebhookAsync_WithAnHttpUrlByDefault_IsRefusedWithoutSendingOrEchoingTheUrl()
	{
		using CountingHandler handler = new();

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => SendAsync(handler, options: null, $"http://hooks.example.test/{SECRET}")).ConfigureAwait(true);

		Assert.Contains(nameof(OpsRotaPlusWebhookOptions.RequireHttps), exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("hooks.example.test", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, handler.Count);
	}

	[Fact]
	public async Task SendWebhookAsync_WithAnHttpUrlAndRequireHttpsOff_Sends()
	{
		using CountingHandler handler = new();
		OpsRotaPlusWebhookOptions options = new() { RequireHttps = false };
		options.AllowedHosts.Add("hooks.example.test");

		bool sent = await SendAsync(handler, options, "http://hooks.example.test/x").ConfigureAwait(true);

		Assert.True(sent);
		Assert.Equal(1, handler.Count);
	}

	[Theory]
	[InlineData("hooks.example.test", "https://hooks.example.test/x")]
	[InlineData("HOOKS.Example.Test", "https://hooks.example.test/x")]
	[InlineData("*.example.test", "https://hooks.example.test/x")]
	[InlineData("*.example.test", "https://a.b.example.test/x")]
	public async Task SendWebhookAsync_ToAnAllowedHost_Sends(string allowed, string url)
	{
		using CountingHandler handler = new();
		OpsRotaPlusWebhookOptions options = new();
		options.AllowedHosts.Add(allowed);

		bool sent = await SendAsync(handler, options, url).ConfigureAwait(true);

		Assert.True(sent);
		Assert.Equal(1, handler.Count);
	}

	[Theory]
	[InlineData("hooks.example.test", "https://other.example.test/SECRET-TOKEN")]
	[InlineData("hooks.example.test", "https://hooks.example.test.attacker.test/SECRET-TOKEN")]
	[InlineData("hooks.example.test", "https://hooks.example.test@attacker.test/SECRET-TOKEN")]
	[InlineData("*.example.test", "https://example.test/SECRET-TOKEN")]
	[InlineData("*.example.test", "https://evilexample.test/SECRET-TOKEN")]
	[InlineData("*.", "https://hooks.example.test./SECRET-TOKEN")]
	public async Task SendWebhookAsync_ToAHostOffTheAllowList_IsRefusedWithoutSendingOrEchoingTheUrl(string allowed, string url)
	{
		using CountingHandler handler = new();
		OpsRotaPlusWebhookOptions options = new();
		options.AllowedHosts.Add(allowed);

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => SendAsync(handler, options, url)).ConfigureAwait(true);

		Assert.Contains(nameof(OpsRotaPlusWebhookOptions.AllowedHosts), exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("example.test", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, handler.Count);
	}

	[Fact]
	public async Task SendWebhookAsync_WithAnEmptyAllowList_IsRefused_AndSaysHowToAllowHosts()
	{
		using CountingHandler handler = new();

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => SendAsync(handler, options: null, $"https://hooks.example.test/{SECRET}")).ConfigureAwait(true);

		Assert.Contains($"{nameof(OpsRotaPlusWebhookOptions)}.{nameof(OpsRotaPlusWebhookOptions.AllowedHosts)}", exception.Message, StringComparison.Ordinal);
		Assert.Contains("'*'", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("hooks.example.test", exception.Message, StringComparison.Ordinal);
		Assert.Equal(0, handler.Count);
	}

	[Theory]
	[InlineData(new object[] { new[] { "*" } })]
	[InlineData(new object[] { new[] { "hooks.example.test", "*" } })]
	public async Task SendWebhookAsync_WithTheWildcardEntry_SendsToAnyHost(string[] allowed)
	{
		ArgumentNullException.ThrowIfNull(allowed);
		using CountingHandler handler = new();
		OpsRotaPlusWebhookOptions options = new();
		foreach (string entry in allowed)
		{
			options.AllowedHosts.Add(entry);
		}

		bool sent = await SendAsync(handler, options, "https://anything.example.net/x").ConfigureAwait(true);

		Assert.True(sent);
		Assert.Equal(1, handler.Count);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	public async Task AddOpsRotaPlusWebhook_WithAConfigureDelegate_AppliesItToTheService(string? serviceKey)
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusWebhook(serviceKey, static options => options.AllowedHosts.Add("hooks.example.test"));
		await using ServiceProvider provider = services.BuildServiceProvider();
		IOpsRotaPlusWebhookNotificationService service = serviceKey is null
			? provider.GetRequiredService<IOpsRotaPlusWebhookNotificationService>()
			: provider.GetRequiredKeyedService<IOpsRotaPlusWebhookNotificationService>(serviceKey);

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => service.SendWebhookAsync("https://other.example.test/x", "{}", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Contains(nameof(OpsRotaPlusWebhookOptions.AllowedHosts), exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, new string[0], false)]
	[InlineData(null, new[] { "hooks.example.test" }, false)]
	[InlineData(null, new[] { "*" }, true)]
	[InlineData(null, new[] { "*", "hooks.example.test" }, false)]
	[InlineData("tenant", new[] { "hooks.example.test" }, false)]
	[InlineData("tenant", new[] { "*" }, true)]
	public void AddOpsRotaPlusWebhook_FollowsRedirectsOnlyForTheWildcardAlone(string? serviceKey, string[] allowed, bool followsRedirects)
	{
		ServiceCollection services = new();
		services.AddOpsRotaPlusWebhook(serviceKey, options =>
		{
			foreach (string entry in allowed)
			{
				options.AllowedHosts.Add(entry);
			}
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		HttpMessageHandler handler = provider.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(serviceKey ?? "OpsRotaPlusWebhook");
		while (handler is DelegatingHandler { InnerHandler: { } inner })
		{
			handler = inner;
		}

		bool follows = handler switch
		{
			SocketsHttpHandler sockets => sockets.AllowAutoRedirect,
			HttpClientHandler client => client.AllowAutoRedirect,
			_ => throw new InvalidOperationException($"Unexpected primary handler {handler.GetType()}."),
		};
		Assert.Equal(followsRedirects, follows);
	}

	private static async Task<bool> SendAsync(CountingHandler handler, OpsRotaPlusWebhookOptions? options, string url)
	{
		using HttpClient httpClient = new(handler, disposeHandler: false);
		OpsRotaPlusWebhookNotificationService service = new(httpClient, NullLogger<OpsRotaPlusWebhookNotificationService>.Instance, redactorProvider: null, options);

		return await service.SendWebhookAsync(url, "{}", TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <summary>Accepts every request and counts them.</summary>
	private sealed class CountingHandler : HttpMessageHandler
	{
		public int Count { get; private set; }

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Count++;
			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
		}
	}
}
