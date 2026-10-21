// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Proves the Sinch registration shares one client between the SMS and the phone call service, and that the phone call service creates its
/// Voice client once.
/// </summary>
/// <remarks>
/// A stand-in client counts the Voice clients it hands out, and those fail on first use, so nothing leaves the process.
/// <c>SinchClient</c> is not disposable, so there is no disposal to prove.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SinchClientOwnershipTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("tenant")]
	public async Task TheTwoServices_ShareOneClient_AndTheVoiceClientIsCreatedOnce(string? serviceKey)
	{
		int clients = 0;
		ISinchClient client = DispatchProxy.Create<ISinchClient, CountingSinchClient>();
		ServiceCollection services = new();
		services.AddKeyedSingleton(new OpsRotaPlusSinchServiceCollectionExtensions.ClientKey(serviceKey), (_, _) =>
		{
			clients++;
			return client;
		});
		Register(services, serviceKey);
		await using ServiceProvider provider = services.BuildServiceProvider();

		_ = provider.GetRequiredKeyedService<IOpsRotaPlusSmsNotificationService>(serviceKey);
		IOpsRotaPlusPhoneCallNotificationService phone = provider.GetRequiredKeyedService<IOpsRotaPlusPhoneCallNotificationService>(serviceKey);
		await Assert.ThrowsAsync<NotSupportedException>(() => phone.GetPhoneCallStatusAsync("call-1", TestContext.Current.CancellationToken)).ConfigureAwait(true);
		await Assert.ThrowsAsync<NotSupportedException>(() => phone.GetPhoneCallStatusAsync("call-2", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(1, clients);
		Assert.Equal(1, ((CountingSinchClient)client).VoiceClients);
	}

	[Fact]
	public void TheRegisteredClient_IsOneInstance_AndNotAPublicServiceOfTheContainer()
	{
		ServiceCollection services = new();
		Register(services, serviceKey: null);
		using ServiceProvider provider = services.BuildServiceProvider();
		OpsRotaPlusSinchServiceCollectionExtensions.ClientKey key = new(null);

		Assert.Same(provider.GetRequiredKeyedService<ISinchClient>(key), provider.GetRequiredKeyedService<ISinchClient>(key));
		Assert.Null(provider.GetService<ISinchClient>());
	}

	private static void Register(ServiceCollection services, string? serviceKey)
	{
		services.AddOpsRotaPlusSinch(serviceKey);
		services.Configure<OpsRotaPlusSinchOptions>(serviceKey ?? Options.DefaultName, static options =>
		{
			options.ProjectId = "placeholder-project";
			options.KeyId = "placeholder-key-id";
			options.KeySecret = "placeholder-key-secret";
			options.ApplicationKey = "placeholder-application-key";
			options.ApplicationSecret = "cGxhY2Vob2xkZXI=";
			options.FromPhoneNumber = "+10000000000";
		});
	}

	/// <summary>A Sinch client that counts the Voice clients it creates.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy.Create instantiates it.")]
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from the type, so it cannot be sealed.")]
	private class CountingSinchClient : DispatchProxy
	{
		public int VoiceClients { get; private set; }

		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
		{
			if (targetMethod?.Name != nameof(ISinchClient.Voice))
			{
				throw new NotSupportedException(targetMethod?.Name);
			}

			VoiceClients++;
			return Create<ISinchVoiceClient, UnusableVoiceClient>();
		}
	}

	/// <summary>A Voice client whose every member fails.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "DispatchProxy.Create instantiates it.")]
	[SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy derives from the type, so it cannot be sealed.")]
	private class UnusableVoiceClient : DispatchProxy
	{
		protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new NotSupportedException(targetMethod?.Name);
	}
}
