// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.Options;

namespace GoldBull.Apps.OpsRotaPlus.Server;

/// <summary>
/// What the host refuses to start with. A service that pages people must not come up open to everybody, or unable to page.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
public sealed class StartupTests
{
	[Fact]
	public void ValidSettings_Start()
	{
		using ServerFactory factory = new(ServerFactory.ValidSettings());

		Assert.NotNull(factory.Services);
	}

	[Theory]
	[InlineData("Authentication:Authority", "")]
	[InlineData("Authentication:Authority", "http://login.example.test")]
	[InlineData("Authentication:Authority", "login.example.test")]
	[InlineData("Authentication:Audience", "")]
	[InlineData("Authentication:Audience", "  ")]
	public void WithoutAuthentication_DoesNotStart(string key, string value) => AssertRefused(key, value, key);

	// Screens that cannot sign a user in, or cannot reach the API, would answer every visitor with an error.
	[Theory]
	[InlineData("Authentication:Mode", "", "Authentication:Mode")]
	[InlineData("Authentication:Mode", "Development", "Development")]
	[InlineData("Authentication:Oidc:ClientId", "", "Authentication:Oidc:ClientId")]
	[InlineData("Authentication:Oidc:Authority", "", "Authentication:Oidc:Authority")]
	[InlineData("OpsRotaPlusApi:BaseAddress", "", "OpsRotaPlusApi:BaseAddress")]
	[InlineData("Ui:RenderMode", "WebAssembly", "Ui:RenderMode")]
	[InlineData("OpsRotaPlus:Screens:Enabled", "perhaps", "OpsRotaPlus:Screens:Enabled")]
	public void WithScreensThatCannotWork_DoesNotStart(string key, string value, string expected) => AssertRefused(key, value, expected);

	[Fact]
	public void AClientSecretWrittenOut_DoesNotStart()
	{
		Exception failure = AssertRefused("Authentication:Oidc:ClientSecret", "invented-literal-client-secret", "secret:");

		Assert.DoesNotContain("invented-literal-client-secret", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void WithoutANotificationAdapter_DoesNotStart()
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		foreach (string key in settings.Keys.Where(static key => key.StartsWith("OpsRotaPlus:Notifications:", StringComparison.Ordinal)).ToArray())
		{
			settings.Remove(key);
		}

		AssertRefused(settings, "OpsRotaPlus:Notifications");
	}

	[Fact]
	public void WithTwoAdaptersForOneChannel_DoesNotStart() =>
		// The second registration would be ignored without a word, so pages would go through the adapter nobody chose.
		AssertRefused("OpsRotaPlus:Notifications:Gmail:SenderEmail", "oncall@example.test", "Gmail");

	[Fact]
	public void AnAdapterSecretWrittenOut_DoesNotStart()
	{
		Exception failure = AssertRefused("OpsRotaPlus:Notifications:Smtp:Password", "invented-literal-password", "secret:");

		Assert.DoesNotContain("invented-literal-password", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void AnAdapterSecretThatCannotBeRead_DoesNotStart()
	{
		using ServerFactory factory = new(With("OpsRotaPlus:Notifications:Smtp:Password", "secret:env:GOLDBULL_TEST_UNSET_SECRET"));

		Assert.ThrowsAny<Exception>(() => factory.Services);
	}

	[Theory]
	[InlineData("OpsRotaPlus:Escalation:FallbackGroupId", "FallbackGroupId")]
	[InlineData("OpsRotaPlus:Escalation:FallbackChannels:0", "FallbackChannels")]
	public void WithoutAFallback_DoesNotStart(string key, string expected)
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings.Remove(key);

		AssertRefused(settings, expected);
	}

	[Fact]
	public void WithoutAFallback_StartsWhenThatIsAllowed()
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings.Remove("OpsRotaPlus:Escalation:FallbackGroupId");
		settings.Remove("OpsRotaPlus:Escalation:FallbackChannels:0");
		settings["OpsRotaPlus:Escalation:AllowNoFallbackGroup"] = "true";
		using ServerFactory factory = new(settings);

		Assert.NotNull(factory.Services);
	}

	[Fact]
	public void AFallbackChannelWithoutAnAdapter_DoesNotStart() =>
		AssertRefused("OpsRotaPlus:Escalation:FallbackChannels:0", "PhoneCall", "PhoneCall");

	[Fact]
	public void WithoutADatabase_DoesNotStart() => AssertRefused("ConnectionStrings:OpsRotaPlus", "", "ConnectionStrings:OpsRotaPlus");

	[Fact]
	public async Task ARouteOfTheApi_AsksForASignedInCaller_WhateverTheSettingsSay()
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();

		// Settings of the workflow API that would open its own routes or let a key in; this host reads none of them.
		settings["WorkflowApi:Authentication:DisableAuthorization"] = "true";
		settings["WorkflowApi:Authentication:ApiKeys:0:Key"] = "invented-api-key-0123456789abcdef0123";
		settings["WorkflowApi:Authentication:ApiKeys:0:Scopes"] = "opsrotaplus.read opsrotaplus.admin";
		using ServerFactory factory = new(settings, "Development");
		using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
		client.DefaultRequestHeaders.Add("X-API-Key", "invented-api-key-0123456789abcdef0123");

		using HttpResponseMessage users = await client.GetAsync(new Uri("/opsrotaplus/v1/users", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.Unauthorized, users.StatusCode);
	}

	[Fact]
	public async Task TheWorkflowControlRoutes_AreNotServed()
	{
		using ServerFactory factory = new(ServerFactory.ValidSettings());
		using HttpClient client = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

		using HttpResponseMessage instances = await client.GetAsync(new Uri("/v1/api/default/instances", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.NotFound, instances.StatusCode);
	}

	private static Dictionary<string, string?> With(string key, string value)
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		settings[key] = value;
		return settings;
	}

	private static Exception AssertRefused(string key, string value, string expected) => AssertRefused(With(key, value), expected);

	// The expected text names the setting at fault, so that a host failing for another reason does not pass.
	private static Exception AssertRefused(IReadOnlyDictionary<string, string?> settings, string expected)
	{
		using ServerFactory factory = new(settings);

		Exception failure = Assert.ThrowsAny<Exception>(() => factory.Services);

		Assert.True(
			failure is InvalidOperationException or OptionsValidationException,
			$"Expected a refusal of the settings, but got {failure.GetType().Name}: {failure.Message}");
		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
		return failure;
	}
}
