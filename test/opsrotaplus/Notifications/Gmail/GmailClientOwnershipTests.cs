// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Google.Apis.Gmail.v1;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves the Gmail registration keeps one <see cref="GmailService"/> for each key and that the container disposes it.
/// </summary>
/// <remarks>
/// The key of the credential is generated for the test, and no request leaves the process: a disposed HTTP client refuses to send.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GmailClientOwnershipTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	public async Task DisposingTheContainer_DisposesTheClientOfTheService(string? serviceKey)
	{
		ServiceCollection services = Register(serviceKey);
		ServiceProvider provider = services.BuildServiceProvider();
		_ = provider.GetRequiredKeyedService<IOpsRotaPlusEmailNotificationService>(serviceKey);
		GmailService client = provider.GetRequiredKeyedService<GmailService>(new OpsRotaPlusGmailServiceCollectionExtensions.ClientKey(serviceKey));

		await provider.DisposeAsync().ConfigureAwait(true);

		await Assert.ThrowsAsync<ObjectDisposedException>(
			() => client.HttpClient.GetAsync(new Uri("http://127.0.0.1:1/"), TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	public void ResolvingTheService_UsesTheRegisteredClient(string? serviceKey)
	{
		int created = 0;
		ServiceCollection services = new();
		services.AddKeyedSingleton(new OpsRotaPlusGmailServiceCollectionExtensions.ClientKey(serviceKey), (_, _) =>
		{
			created++;
			return new GmailService();
		});
		Register(serviceKey, services);
		using ServiceProvider provider = services.BuildServiceProvider();

		_ = provider.GetRequiredKeyedService<IOpsRotaPlusEmailNotificationService>(serviceKey);

		Assert.Equal(1, created);
	}

	[Fact]
	public void TheClient_IsNotAPublicServiceOfTheContainer()
	{
		using ServiceProvider provider = Register(serviceKey: null).BuildServiceProvider();

		Assert.Null(provider.GetService<GmailService>());
	}

	private static ServiceCollection Register(string? serviceKey, ServiceCollection? services = null)
	{
		services ??= new();
		using RSA rsa = RSA.Create(2048);
		string privateKey = rsa.ExportPkcs8PrivateKeyPem();
		services.AddOpsRotaPlusGmail(serviceKey);
		services.Configure<OpsRotaPlusGmailOptions>(serviceKey ?? Options.DefaultName, options =>
		{
			options.ServiceAccountEmail = "sender@project.example.test";
			options.PrivateKey = privateKey;
			options.SenderEmail = "oncall@example.test";
		});

		return services;
	}
}
